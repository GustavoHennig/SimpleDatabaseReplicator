using System;
using Ardalis.SmartEnum.SystemTextJson;
using System.Text.Json.Serialization;
using SimpleDatabaseReplicator.SQL.Databases;

namespace SimpleDatabaseReplicator.Util
{
    public class StoredConnection
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = "";

        [JsonConverter(typeof(SmartEnumNameConverter<DbTypeEnum, int>))]
        public DbTypeEnum DbProvider { get; set; }

        public string ConnectionString { get; set; } = "";

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(Name) ? Id.ToString() : Name;
        }
    }
}

