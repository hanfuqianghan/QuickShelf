using System;
using System.Collections.Generic;
using System.IO;

namespace QuickShelf
{
    public sealed class ConfigurationBundle
    {
        public const string ProductName = "QuickShelf";
        public const int CurrentSchemaVersion = 1;

        public string Product { get; set; } = ProductName;
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string QuickShelfVersion { get; set; } = QuickShelfInfo.VersionText;
        public DateTime ExportedAt { get; set; } = DateTime.Now;
        public ShelfLibrary Library { get; set; }
        public AppSettings Settings { get; set; }

        public static ConfigurationBundle Create(ShelfLibrary library,
            AppSettings settings)
        {
            return new ConfigurationBundle
            {
                Product = ProductName,
                SchemaVersion = CurrentSchemaVersion,
                QuickShelfVersion = QuickShelfInfo.VersionText,
                ExportedAt = DateTime.Now,
                Library = library ?? new ShelfLibrary(),
                Settings = settings ?? new AppSettings()
            };
        }

        public static string ExportJson(ShelfLibrary library, AppSettings settings)
        {
            return JsonCodec.Serialize(Create(library, settings));
        }

        public static ConfigurationBundle ImportJson(string json)
        {
            ConfigurationBundle bundle;
            try
            {
                bundle = JsonCodec.Deserialize<ConfigurationBundle>(json);
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("配置文件格式无效。", ex);
            }

            if (bundle == null)
                throw new InvalidDataException("配置文件为空。");
            if (!string.Equals(bundle.Product, ProductName,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("这不是 QuickShelf 配置文件。");
            if (bundle.SchemaVersion <= 0 ||
                bundle.SchemaVersion > CurrentSchemaVersion)
                throw new InvalidDataException("配置文件版本不受支持。");
            if (bundle.Library == null)
                throw new InvalidDataException("配置文件缺少资料库。");

            if (bundle.Library.Items == null)
                bundle.Library.Items = new List<ShelfItem>();
            if (bundle.Library.Sections == null)
                bundle.Library.Sections = new List<string>();
            bundle.Library.EnsureSections();
            if (bundle.Settings == null)
                bundle.Settings = new AppSettings();
            ShortcutCatalog.Ensure(bundle.Settings);
            return bundle;
        }

        public static string BackUpCurrent()
        {
            try
            {
                string folder = Path.Combine(AppPaths.Root, "backups",
                    DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(folder);
                if (File.Exists(AppPaths.LibraryFile))
                    File.Copy(AppPaths.LibraryFile,
                        Path.Combine(folder, "library.json"), true);
                if (File.Exists(AppPaths.SettingsFile))
                    File.Copy(AppPaths.SettingsFile,
                        Path.Combine(folder, "settings.json"), true);
                return folder;
            }
            catch
            {
                return null;
            }
        }

        public static void Apply(ConfigurationBundle bundle)
        {
            if (bundle == null) throw new ArgumentNullException(nameof(bundle));
            SettingsStore.Replace(bundle.Settings);
            LibraryStore.Replace(bundle.Library);
            PaletteForm.RefreshCurrent();
            LibraryForm.RefreshCurrent(true);
        }
    }
}
