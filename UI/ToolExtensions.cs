using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using Aprillz.MewUI;
using SimpleDatabaseReplicator.SQL.Databases;
using SimpleDatabaseReplicator.Util;

namespace SimpleDatabaseReplicator.UI;

public abstract class ToolExtension(string name, string description, DbTypeEnum pairProvider = null)
{
    public string Name { get; } = name;
    public string Description { get; } = description;
    public DbTypeEnum PairProvider { get; } = pairProvider;
    public abstract Window CreateWindow(StoredConnection source, StoredConnection target);
}

internal static class ToolExtensions
{
    internal static IReadOnlyList<ToolExtension> Load(string directory, Action<string> logError)
    {
        var tools = new List<ToolExtension>();
        if (!Directory.Exists(directory)) return tools;

        string[] files;
        try
        {
            files = Directory.GetFiles(directory, "Replicator.*.dll");
        }
        catch (Exception ex)
        {
            logError($"Cannot list extensions: {ex.Message}");
            return tools;
        }

        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            try
            {
                var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
                var type = assembly.GetExportedTypes().Single(t => !t.IsAbstract && t.IsSubclassOf(typeof(ToolExtension)));
                var tool = (ToolExtension)Activator.CreateInstance(type);
                if (string.IsNullOrWhiteSpace(tool.Name) || tools.Any(t => string.Equals(t.Name, tool.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Missing or duplicate tool name.");
                tools.Add(tool);
            }
            catch (Exception ex)
            {
                logError($"Cannot load {Path.GetFileName(file)}: {ex.GetBaseException().Message}");
            }
        }
        return tools;
    }
}
