using System;
using System.Collections.Generic;
using System.Linq;
using Lively.Models;

namespace Lively.Common.Helpers.Storage
{
    // Core owns application rules. Readers receive detached copies;
    // a replacement is published only after persistence succeeds.
    public sealed class ApplicationRulesStore
    {
        private readonly object gate = new object();
        private readonly ProtectedJsonStorage<List<ApplicationRulesModel>> storage;
        private List<ApplicationRulesModel> current;

        public ApplicationRulesStore(string path)
        {
            storage = new(path, ApplicationRulesJsonWriter.Serialize);
        }

        public string Reload()
        {
            lock (gate)
            {
                var loaded = storage.LoadOrCreate(() => new List<ApplicationRulesModel>());
                current = Clone(loaded);
                return storage.LastRecoveryMessage;
            }
        }

        public List<ApplicationRulesModel> GetSnapshot()
        {
            lock (gate)
                return Clone(RequireCurrent());
        }

        public void Replace(IEnumerable<ApplicationRulesModel> rules)
        {
            lock (gate)
            {
                RequireCurrent();
                var candidate = Clone(rules);
                storage.Save(candidate);
                current = candidate;
            }
        }

        public void SaveCurrent()
        {
            lock (gate)
                storage.Save(RequireCurrent());
        }

        private List<ApplicationRulesModel> RequireCurrent() =>
            current ?? throw new InvalidOperationException("Application rules have not loaded.");

        private static List<ApplicationRulesModel> Clone(IEnumerable<ApplicationRulesModel> rules) =>
            rules.Select(rule => new ApplicationRulesModel(rule.AppName, rule.Rule)).ToList();
    }
}
