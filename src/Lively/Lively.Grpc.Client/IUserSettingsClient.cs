using Lively.Models;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Lively.Grpc.Client
{
    public interface IUserSettingsClient
    {
        SettingsModel Settings { get; }
        // Detached snapshot; edit through the acknowledged replacement operation.
        List<ApplicationRulesModel> AppRules { get; }
        Task<List<ApplicationRulesModel>> EditAppRulesAsync(Func<List<ApplicationRulesModel>, bool> edit);
        Task SaveAsync<T>();
        void Save<T>();
        Task LoadAsync<T>();
        void Load<T>();
    }
}