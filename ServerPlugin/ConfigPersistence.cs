using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using PluginSdk.Config;

namespace AutoPromote
{
    // Regular servers own their XML; staged/managed deployments own their
    // canonical settings. Hub versus local development source is irrelevant.
    internal sealed class ConfigPersistence : IDisposable
    {
        private readonly Settings config;
        private readonly string path;
        private readonly object gate = new object();
        private readonly bool managed;
        private bool dirty, disposed;

        internal ConfigPersistence(Settings config, string path)
        {
            this.config = config;
            this.path = path;
            // Optional API: older PluginSdk builds predate managed config.
            // Reflect the documented public property to retain compatibility.
            var type = typeof(ConfigStorage).Assembly.GetType("PluginSdk.Config.ManagedPluginConfiguration");
            var required = type?.GetProperty("Required", BindingFlags.Public | BindingFlags.Static);
            managed = required != null && (bool)required.GetValue(null, null);
            if (managed)
            {
                Plugin.Log.Info("Configuration persistence: deployment-managed; local XML writes disabled.");
                return;
            }
            config.PropertyChanged += OnChanged;
            lock (gate)
            {
                Plugin.Log.Info("Configuration persistence: local XML at " + path);
                if (!File.Exists(path))
                {
                    dirty = true;
                    SaveIfDirty();
                }
            }
        }

        private void OnChanged(object sender, PropertyChangedEventArgs args)
        {
            lock (gate)
            {
                if (disposed || managed) return;
                dirty = true;
                SaveIfDirty();
            }
        }

        // Call only under gate. SDK writes atomically; failed writes remain
        // dirty for retry at the next edit or orderly shutdown.
        private void SaveIfDirty()
        {
            if (managed || !dirty) return;
            try
            {
                ConfigStorage.SaveXml(config, path);
                dirty = false;
                Plugin.Log.Info("Configuration saved to " + path);
            }
            catch (Exception ex)
            {
                Plugin.Log.Error("Configuration save failed; edits may not survive restart. Path: " + path, ex);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                if (!managed) config.PropertyChanged -= OnChanged;
                SaveIfDirty();
            }
        }
    }
}
