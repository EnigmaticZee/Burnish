using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Burnish.Core
{
    /// <summary>A small file of Burnish's own.</summary>
    static class SavedFile
    {
        static DataContractJsonSerializer Json<T>() => new DataContractJsonSerializer(typeof(T), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

        /// <summary>A damaged file is put aside, not deleted, and a new one takes its place.</summary>
        public static T Load<T>(string path) where T : class, new()
        {
            if (!File.Exists(path)) return new T();
            try
            {
                using (var file = File.OpenRead(path)) return (T)Json<T>().ReadObject(file) ?? new T();
            }
            catch (Exception e) when (e is SerializationException || e is FormatException || e is InvalidCastException)
            {
                string aside = path + ".damaged";
                File.Delete(aside);
                File.Move(path, aside);
                return new T();
            }
        }

        /// <summary>Writes a new file first, so a crash half way never damages the saved one.</summary>
        public static void Save<T>(T what, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string next = path + ".new";
            using (var file = File.Create(next)) Json<T>().WriteObject(file, what);
            if (File.Exists(path)) File.Replace(next, path, null);
            else File.Move(next, path);
        }
    }
}
