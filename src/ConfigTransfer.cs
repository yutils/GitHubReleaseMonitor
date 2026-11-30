using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace GitHubReleaseMonitor
{
    [DataContract]
    internal sealed class ConfigExportRepo
    {
        [DataMember(Name = "name", Order = 1)] public string Name = "";
        [DataMember(Name = "owner", Order = 2)] public string Owner = "";
        [DataMember(Name = "repo", Order = 3)] public string Repo = "";
        [DataMember(Name = "enabled", Order = 4)] public bool Enabled = true;
        [DataMember(Name = "notify", Order = 5)] public bool Notify = true;
        [DataMember(Name = "includePrerelease", Order = 6)] public bool IncludePrerelease = false;
        [DataMember(Name = "intervalMinutes", Order = 7)] public int IntervalMinutes = 0;
    }

    [DataContract]
    internal sealed class ConfigExportFile
    {
        [DataMember(Name = "app", Order = 1)] public string App = "GitHubReleaseMonitor";
        [DataMember(Name = "version", Order = 2)] public int Version = 2;
        [DataMember(Name = "exportedAt", Order = 3)] public string ExportedAt = "";
        [DataMember(Name = "defaultIntervalMinutes", Order = 4)] public int DefaultIntervalMinutes = 0;
        [DataMember(Name = "repos", Order = 5)] public List<ConfigExportRepo> Repos = new List<ConfigExportRepo>();
    }

    internal sealed class ConfigImportResult
    {
        public int Added;
        public int Duplicates;
        public int Invalid;
        public bool DefaultIntervalChanged;
    }

    internal static class ConfigTransfer
    {
        public const string DefaultFileName = "GitHubReleaseMonitor_config.json";

        public static void Export(string path, IList<RepoConfig> repos, int defaultIntervalMinutes)
        {
            ConfigExportFile file = new ConfigExportFile();
            file.ExportedAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            file.DefaultIntervalMinutes = defaultIntervalMinutes;
            if (repos != null)
            {
                foreach (RepoConfig repo in repos)
                {
                    if (repo == null) continue;
                    if (string.IsNullOrEmpty(repo.Owner) || string.IsNullOrEmpty(repo.Repo)) continue;
                    ConfigExportRepo item = new ConfigExportRepo();
                    item.Name = repo.Name ?? "";
                    item.Owner = repo.Owner;
                    item.Repo = repo.Repo;
                    item.Enabled = repo.Enabled;
                    item.Notify = repo.Notify;
                    item.IncludePrerelease = repo.IncludePrerelease;
                    item.IntervalMinutes = repo.IntervalMinutes;
                    file.Repos.Add(item);
                }
            }

            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(typeof(ConfigExportFile));
            using (FileStream stream = File.Create(path))
            {
                serializer.WriteObject(stream, file);
            }
        }

        public static ConfigImportResult Import(string path, AppConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");

            ConfigExportFile file;
            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(typeof(ConfigExportFile));
            using (Stream stream = JsonFile.OpenRead(path))
            {
                file = serializer.ReadObject(stream) as ConfigExportFile;
            }

            ConfigImportResult result = new ConfigImportResult();
            if (file == null) return result;

            // v0.0.6 files carry the default interval. Older files leave it at 0,
            // so the current setting is kept when upgrading or importing them.
            if (file.DefaultIntervalMinutes >= 1 && file.DefaultIntervalMinutes <= 1440 &&
                file.DefaultIntervalMinutes != config.Settings.IntervalMinutes)
            {
                config.Settings.IntervalMinutes = file.DefaultIntervalMinutes;
                result.DefaultIntervalChanged = true;
            }

            if (file.Repos == null) return result;

            foreach (ConfigExportRepo item in file.Repos)
            {
                if (item == null)
                {
                    result.Invalid++;
                    continue;
                }

                string raw = (item.Owner ?? "").Trim() + "/" + (item.Repo ?? "").Trim();
                string owner;
                string repo;
                if (!GitHubSlug.TryParse(raw, out owner, out repo))
                {
                    result.Invalid++;
                    continue;
                }

                if (Exists(config.Repos, owner, repo))
                {
                    result.Duplicates++;
                    continue;
                }

                RepoConfig repoConfig = new RepoConfig();
                repoConfig.Id = Guid.NewGuid().ToString("N");
                repoConfig.Name = string.IsNullOrEmpty(item.Name) ? repo : item.Name.Trim();
                repoConfig.Owner = owner;
                repoConfig.Repo = repo;
                repoConfig.Enabled = item.Enabled;
                repoConfig.Notify = item.Notify;
                repoConfig.IncludePrerelease = item.IncludePrerelease;
                repoConfig.IntervalMinutes = item.IntervalMinutes >= 1 && item.IntervalMinutes <= 1440
                    ? item.IntervalMinutes
                    : 0;
                repoConfig.ResetTracking();
                config.Repos.Add(repoConfig);
                result.Added++;
            }

            return result;
        }

        private static bool Exists(IList<RepoConfig> repos, string owner, string repo)
        {
            if (repos == null) return false;
            foreach (RepoConfig existing in repos)
            {
                if (existing == null) continue;
                if (string.Equals(existing.Owner, owner, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(existing.Repo, repo, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
