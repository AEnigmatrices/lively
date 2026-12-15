using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace Lively.Common.Helpers.Storage
{
    public static class JsonStorage<T>
    {
        public static T LoadData(string filePath)
        {
            using StreamReader file = File.OpenText(filePath);
            return ReadData(file);
        }

        internal static T ReadData(TextReader file)
        {
            var serializer = new JsonSerializer
            {
                //TypeNameHandling = TypeNameHandling.Auto
            };
            var tmp = (T)serializer.Deserialize(file, typeof(T));

            //if file is corrupted, json can return null.
            return (tmp != null ? tmp : throw new ArgumentNullException("json null/corrupt"));
        }

        public static void StoreData(string filePath, T data) => StoreData(filePath, data, replaceExisting: true);

        internal static void StoreData(string filePath, T data, bool replaceExisting)
        {
            AtomicFileWriter.Write(filePath, stream => WriteData(stream, data), replaceExisting);
        }

        internal static void WriteData(Stream stream, T data)
        {
            JsonSerializer serializer = new JsonSerializer
            {
                Formatting = Formatting.Indented,
                //serializer.Converters.Add(new JavaScriptDateTimeConverter());
                NullValueHandling = NullValueHandling.Include,
                //TypeNameHandling = TypeNameHandling.Auto,
            };

            using StreamWriter sw = new StreamWriter(stream, new UTF8Encoding(false, true), 1024, leaveOpen: true);
            using JsonWriter writer = new JsonTextWriter(sw);
            serializer.Serialize(writer, data, typeof(T));
        }
    }
}
