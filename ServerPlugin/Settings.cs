using System.Collections.Generic;
using PluginSdk.Config;

namespace AutoPromote
{
    // Only real, non-owner promotion levels are exposed.
    public enum PromotionRole { Scripter, Moderator, SpaceMaster, Admin }

    public sealed class Settings : PluginConfig
    {
        private bool enabled = true, all, existing = true, log = true;
        private PromotionRole role = PromotionRole.Admin;
        private List<string> allow = new List<string>(), exclude = new List<string>();

        [BoolOption("Enable automatic player promotion")]
        public bool Enabled { get => enabled; set => SetField(ref enabled, value); }

        [BoolOption("DANGER: grant the selected role to every eligible connected player. Trusted test servers only.")]
        public bool PromoteAllPlayers { get => all; set => SetField(ref all, value); }

        [EnumOption("Target native game role. Existing higher roles are never lowered.")]
        public PromotionRole PromotionLevel { get => role; set => SetField(ref role, value); }

        [BoolOption("Also evaluate players already connected when the plugin starts or promotion policy changes")]
        public bool PromoteExistingPlayers { get => existing; set => SetField(ref existing, value); }

        [ListOption(description: "Allowed SteamID64 account IDs as decimal strings; used when PromoteAllPlayers is off")]
        public List<string> SteamIdAllowList { get => allow; set => SetField(ref allow, value ?? new List<string>()); }

        [ListOption(description: "Excluded SteamID64 account IDs; overrides every other eligibility rule")]
        public List<string> SteamIdExcludeList { get => exclude; set => SetField(ref exclude, value ?? new List<string>()); }

        [BoolOption("Log successful native promotion requests and verified promotions")]
        public bool LogPromotions { get => log; set => SetField(ref log, value); }
    }
}
