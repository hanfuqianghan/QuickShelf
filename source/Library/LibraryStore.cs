using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QuickShelf
{
    public static class LibraryStore
    {
        public static ShelfItem CloneItem(ShelfItem item)
        {
            if (item == null) return null;
            string json = JsonCodec.Serialize(new ShelfLibrary
            {
                Items = new List<ShelfItem> { item }
            });
            var copy = JsonCodec.Deserialize<ShelfLibrary>(json)?.Items?.FirstOrDefault();
            return copy ?? item;
        }

        private static ShelfLibrary _library;
        private static readonly object Gate = new object();

        public static ShelfLibrary Library
        {
            get
            {
                lock (Gate)
                {
                    if (_library == null) _library = LoadOrCreate();
                    return _library;
                }
            }
        }

        public static void Reload()
        {
            lock (Gate) _library = LoadOrCreate();
        }

        private static ShelfLibrary LoadOrCreate()
        {
            try
            {
                if (File.Exists(AppPaths.LibraryFile))
                {
                    string json = File.ReadAllText(AppPaths.LibraryFile);
                    var lib = JsonCodec.Deserialize<ShelfLibrary>(json);
                    if (lib != null)
                    {
                        lib.Items ??= new System.Collections.Generic.List<ShelfItem>();
                        lib.Sections ??= new System.Collections.Generic.List<string>();
                        lib.EnsureSections();
                        return lib;
                    }
                }
            }
            catch
            {
                BackupBroken();
            }

            var starter = StarterLibrary.Build();
            starter.EnsureSections();
            try { Save(starter); } catch { }
            return starter;
        }

        private static void BackupBroken()
        {
            try
            {
                if (File.Exists(AppPaths.LibraryFile))
                {
                    string target = AppPaths.LibraryFile + ".broken-" +
                                    DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    File.Move(AppPaths.LibraryFile, target);
                }
            }
            catch
            {
            }
        }

        public static void Save(ShelfLibrary library)
        {
            lock (Gate)
            {
                library.EnsureSections();
                _library = library;
                try
                {
                    string json = JsonCodec.Serialize(library);
                    Directory.CreateDirectory(AppPaths.Root);
                    File.WriteAllText(AppPaths.LibraryFile, json);
                }
                catch
                {
                }
            }
        }

        public static void Save()
        {
            if (_library != null) Save(_library);
        }

        public static string ExportJson(ShelfLibrary library)
        {
            return JsonCodec.Serialize(Clone(library));
        }

        public static ShelfLibrary ImportJson(string json)
        {
            var lib = JsonCodec.Deserialize<ShelfLibrary>(json);
            if (lib == null) throw new InvalidDataException("Not a QuickShelf library.");
            lib.Items ??= new System.Collections.Generic.List<ShelfItem>();
            lib.Sections ??= new System.Collections.Generic.List<string>();
            lib.EnsureSections();
            return lib;
        }

        private static ShelfLibrary Clone(ShelfLibrary library)
        {
            if (library == null) return null;
            string json = JsonCodec.Serialize(library);
            var copy = JsonCodec.Deserialize<ShelfLibrary>(json);
            copy.Items ??= new List<ShelfItem>();
            copy.Sections ??= new List<string>();
            copy.EnsureSections();
            return copy;
        }

        public static void Replace(ShelfLibrary library)
        {
            if (library == null) throw new ArgumentNullException(nameof(library));
            Save(library);
        }
    }
}
