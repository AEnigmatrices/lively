using Lively.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lively.Common.Helpers.Storage
{
    // Candidate writer for the application-rule document only. Keep the
    // established reader for historical input, recovery and IPC. No caller
    // switches to this writer until its compatibility evidence is verified.
    public static class ApplicationRulesJsonWriter
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static byte[] Serialize(List<ApplicationRulesModel> rules)
        {
            ArgumentNullException.ThrowIfNull(rules);

            // System.Text.Json can substitute invalid UTF-16 with replacement
            // characters. Reject invalid names rather than changing them.
            foreach (var rule in rules)
                if (rule?.AppName != null)
                    StrictUtf8.GetByteCount(rule.AppName);

            var bytes = JsonSerializer.SerializeToUtf8Bytes(rules, ApplicationRulesJsonContext.Default.ApplicationRules);

            // Confirm that the exact candidate bytes remain readable by the
            // established serializer and preserve the supplied rule values.
            // This is a compatibility gate, not a concurrent mutation lock.
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var restored = JsonStorage<List<ApplicationRulesModel>>.ReadData(reader);
            if (restored.Count != rules.Count)
                throw new InvalidDataException("Generated application rules changed the document count.");
            for (int i = 0; i < rules.Count; i++)
            {
                var expected = rules[i];
                var actual = restored[i];
                if ((expected == null) != (actual == null) ||
                    (expected != null && (expected.AppName != actual.AppName || expected.Rule != actual.Rule)))
                    throw new InvalidDataException("Generated application rules changed a persisted value.");
            }
            return bytes;
        }
    }

    [JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(List<ApplicationRulesModel>), TypeInfoPropertyName = "ApplicationRules")]
    internal partial class ApplicationRulesJsonContext : JsonSerializerContext
    {
    }
}
