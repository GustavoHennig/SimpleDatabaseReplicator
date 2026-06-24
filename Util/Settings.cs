using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SimpleDatabaseReplicator.PgLogical;

namespace SimpleDatabaseReplicator.Util
{
    public class Settings
    {
        public static string SettingsFile = "settings.json";
        public static Settings Default = new Settings();


        static Settings()
        {
            SettingsFile = Path.Combine(new FileInfo(Assembly.GetExecutingAssembly().Location).DirectoryName, SettingsFile);
        }
        public static void Save()
        {
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(Default));
        }
        public static void Load()
        {
            if (!File.Exists(SettingsFile))
            {
                return;
            }

            Default = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile)) ?? new Settings();
            Default.ReplicationTasks ??= new List<ReplicationTaskInfo>();
            Default.Connections ??= new List<StoredConnection>();
            Default.PgLogicalConfigurations ??= new List<PgLogicalReplicationConfiguration>();




            if (Default.Culture != null)
            {
                var culture = CultureInfo.GetCultureInfoByIetfLanguageTag(Default.Culture);
                System.Threading.Thread.CurrentThread.CurrentCulture = culture;
                System.Threading.Thread.CurrentThread.CurrentUICulture = culture;

                // Fix garbage data
                foreach (var task in Default.ReplicationTasks)
                {
                    task.SourceTables = task.SourceTables.Where(t => !string.IsNullOrEmpty(t.TableName)).ToList();
                    foreach (var table in task.SourceTables)
                    {
                        //foreach (var column in table.Columns)
                        //{
                        //}
                        table.Columns = table.Columns.Where(c => !string.IsNullOrEmpty(c.Name)).ToList();
                    }
                }

            }
        }
        public List<ReplicationTaskInfo> ReplicationTasks { get; set; } = new List<ReplicationTaskInfo>();
        public List<StoredConnection> Connections { get; set; } = new List<StoredConnection>();
        public List<PgLogicalReplicationConfiguration> PgLogicalConfigurations { get; set; } = new List<PgLogicalReplicationConfiguration>();
        public DateTime MinDateTime = new DateTime(1800, 1, 1);

        public int SplitterDistance { get; set; }

        public Dictionary<int, int> ReplicationTasksColumnWidths { get; set; } = new Dictionary<int, int>();

        public string Culture { get; set; }
        public Dictionary<int, int> TableEditColumnsColumnWidths { get; set; } = new Dictionary<int, int>();
        public string SchemaCompareSourceConnectionId { get; set; }
        public string SchemaCompareTargetConnectionId { get; set; }
    }
}
