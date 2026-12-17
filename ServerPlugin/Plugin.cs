using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using PluginSdk.Commands;
using PluginSdk.Config;
using PluginSdk.Logging;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.FileSystem;
using VRage.Game.ModAPI;
using VRage.Plugins;

namespace AutoPromote
{
    public sealed class Plugin : IPlugin
    {
        internal static readonly Logger Log = Logger.Create("AutoPromote");
        internal static Plugin Instance { get; private set; }
        public Settings PluginConfig { get; private set; }

        private ConfigPersistence persistence;
        private readonly List<IMyPlayer> players = new List<IMyPlayer>();
        private readonly HashSet<ulong> seen = new HashSet<ulong>();
        private readonly HashSet<ulong> online = new HashSet<ulong>();
        private readonly Dictionary<ulong, int> pending = new Dictionary<ulong, int>();
        private MySession session;
        private bool initialized, sampled, ready, invalidLogged, universalLogged, whitelistLogged;
        private int ticks, revision, appliedRevision = -1;
        private int confirmed, failures;
        private const int ScanIntervalTicks = 60;
        private const int MaxAttempts = 3;

        public void Init(object gameInstance)
        {
            try
            {
                var path = Path.Combine(MyFileSystem.UserDataPath, "Storage", "AutoPromote.Magnetar.xml");
                PluginConfig = ConfigStorage.LoadXml<Settings>(path);
                persistence = new ConfigPersistence(PluginConfig, path);
                PluginConfig.PropertyChanged += OnPolicyChanged;
                Instance = this;
                ServerCommands.Register(typeof(Plugin).Assembly, typeof(AdminCommands));
                ready = true;
                Log.Info("Loaded. All-player promotion is " + (PluginConfig.PromoteAllPlayers ? "ON" : "OFF") + ".");
            }
            catch (Exception ex)
            {
                ready = false;
                Log.Error("Initialization failed; automatic promotion disabled.", ex);
            }
        }

        private void OnPolicyChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName != nameof(Settings.LogPromotions))
                Interlocked.Increment(ref revision);
        }

        public void Update()
        {
            if (!ready || ++ticks < ScanIntervalTicks) return;
            ticks = 0;
            try { Scan(); }
            catch (Exception ex)
            {
                // Fail closed on unexpected API errors, rather than retry every tick.
                ready = false;
                pending.Clear();
                Log.Error("Automatic promotion stopped after an unexpected error. Inspect logs and restart.", ex);
            }
        }

        private void Reset(MySession current)
        {
            session = current;
            sampled = false;
            initialized = false;
            seen.Clear();
            online.Clear();
            pending.Clear();
            players.Clear();
            appliedRevision = -1;
            invalidLogged = universalLogged = whitelistLogged = false;
        }

        private void Scan()
        {
            var current = MySession.Static;
            if (!ReferenceEquals(session, current)) Reset(current);
            var multiplayer = MyAPIGateway.Multiplayer;
            var collection = multiplayer?.Players;
            if (current == null || !current.Ready || multiplayer == null || !multiplayer.IsServer || collection == null)
                return;

            players.Clear();
            collection.GetPlayers(players);
            online.Clear();
            foreach (var player in players)
                if (player != null && !player.IsBot && player.SteamUserId != 0)
                    online.Add(player.SteamUserId);
            seen.RemoveWhere(id => !online.Contains(id));
            var remove = new List<ulong>();
            foreach (var pair in pending)
                if (!online.Contains(pair.Key)) remove.Add(pair.Key);
            foreach (var id in remove) pending.Remove(id);

            var cfg = PluginConfig;
            int rev = Volatile.Read(ref revision);
            bool changed = rev != appliedRevision;
            if (changed)
            {
                appliedRevision = rev;
                pending.Clear();
                invalidLogged = false;
                universalLogged = false;
            }
            // The launch-time Quasar whitelist can admit pending authorization
            // players briefly. Do not grant privileges on that admission path.
            bool whitelist = string.Equals(Environment.GetEnvironmentVariable("QUASAR_PLAYER_WHITELIST"),
                "true", StringComparison.OrdinalIgnoreCase);
            if (whitelist && !whitelistLogged)
            {
                whitelistLogged = true;
                Log.Warning("Quasar whitelist launch flag is active; AutoPromote is inhibited. Use Quasar player-access roles instead.");
            }
            HashSet<ulong> allow, exclude;
            bool valid = PromotionPolicy.TryParseIds(cfg.SteamIdAllowList, out allow);
            valid = PromotionPolicy.TryParseIds(cfg.SteamIdExcludeList, out exclude) && valid;
            MyPromoteLevel target;
            switch (cfg.PromotionLevel)
            {
                case PromotionRole.Scripter: target = MyPromoteLevel.Scripter; break;
                case PromotionRole.Moderator: target = MyPromoteLevel.Moderator; break;
                case PromotionRole.SpaceMaster: target = MyPromoteLevel.SpaceMaster; break;
                case PromotionRole.Admin: target = MyPromoteLevel.Admin; break;
                default: target = MyPromoteLevel.None; valid = false; break;
            }
            if (!valid && !invalidLogged)
            {
                invalidLogged = true;
                Log.Warning("Invalid account ID or promotion role; no players will be promoted until corrected.");
            }
            bool enabled = cfg.Enabled && valid && !whitelist;
            if (enabled && cfg.PromoteAllPlayers && !universalLogged)
            {
                universalLogged = true;
                Log.Warning("Universal player promotion is active. Only use on trusted test servers.");
            }

            // Track all connected players even when disabled. On initial scan
            // or policy changes, existing players are only considered if opted in.
            bool includeExisting = (!sampled || changed) && cfg.PromoteExistingPlayers;
            if (!sampled && !cfg.PromoteExistingPlayers) seen.UnionWith(online);
            sampled = true;
            initialized = true;
            foreach (var id in online)
            {
                bool joined = seen.Add(id);
                if (!enabled || !PromotionPolicy.Eligible(id, false, true, cfg.PromoteAllPlayers, allow, exclude))
                {
                    pending.Remove(id);
                    continue;
                }
                if (joined || includeExisting)
                    pending[id] = 0;
            }

            // Verify/attempt on game thread; never retain IMyPlayer objects.
            // An already-admin or higher account needs no native request.
            var work = new List<ulong>(pending.Keys);
            foreach (var id in work)
            {
                int attempts = pending[id];
                var level = current.GetUserPromoteLevel(id);
                if (!PromotionPolicy.ShouldPromote((int)level, (int)target))
                {
                    if (attempts > 0 && level >= target)
                    {
                        confirmed++;
                        if (cfg.LogPromotions) Log.Info("Promotion verified for " + id + ": " + level);
                    }
                    pending.Remove(id);
                    continue;
                }
                if (attempts >= MaxAttempts)
                {
                    failures++;
                    Log.Warning("Could not verify promotion for " + id + " after " + attempts + " requests; will not retry until rejoin or policy re-evaluation.");
                    pending.Remove(id);
                    continue;
                }
                // Quasar applies SDK settings on the game thread. Recheck
                // eligibility just before issuing the native server request.
                if (!cfg.Enabled || Volatile.Read(ref revision) != rev) break;
                pending[id] = attempts + 1;
                current.SetUserPromoteLevel(id, target);
                if (cfg.LogPromotions) Log.Info("Requested promotion for " + id + ": " + level + " -> " + target);
                // Most builds apply locally immediately; otherwise confirm on next scan.
                if (current.GetUserPromoteLevel(id) >= target)
                {
                    confirmed++;
                    pending.Remove(id);
                    if (cfg.LogPromotions) Log.Info("Promotion verified for " + id + ": " + target);
                }
            }
            players.Clear();
        }

        internal string Status()
        {
            var cfg = PluginConfig;
            if (cfg == null) return "Configuration unavailable.";
            return $"Ready={ready}; world sampled={initialized}; Enabled={cfg.Enabled}; All={cfg.PromoteAllPlayers}; Role={cfg.PromotionLevel}; " +
                $"Existing={cfg.PromoteExistingPlayers}; connected={online.Count}; pending={pending.Count}; confirmed={confirmed}; failed={failures}; whitelist inhibited={whitelistLogged}.";
        }

        public void Dispose()
        {
            ready = false;
            if (PluginConfig != null) PluginConfig.PropertyChanged -= OnPolicyChanged;
            persistence?.Dispose();
            persistence = null;
            Reset(null);
            if (ReferenceEquals(Instance, this)) Instance = null;
        }
    }

    [CommandRoot("autopromote", "AutoPromote", "Automatic promotion diagnostics")]
    public sealed class AdminCommands : CommandModule
    {
        [Command("status", "Show current promotion policy and counts")]
        [Permission(MyPromoteLevel.Admin)]
        public string Status() => Plugin.Instance == null ? "Plugin unavailable." : Plugin.Instance.Status();
    }
}
