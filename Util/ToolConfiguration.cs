using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimpleDatabaseReplicator.Util;

public sealed class ToolConfiguration
{
    public string Tool { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid ConnectionAId { get; set; }
    public Guid ConnectionBId { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement> Options { get; set; } = new();

    public override string ToString() => Name;
}

public abstract class ToolSettings
{
    public List<ToolConfiguration> ToolConfigurations { get; set; } = new();

    // Read settings and exports created before pglogical became an optional tool.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ToolConfiguration> PgLogicalConfigurations
    {
        get => null;
        set
        {
            if (value == null) return;
            foreach (var config in value)
            {
                config.Tool = "pglogical";
                ToolConfigurations.Add(config);
            }
        }
    }
}
