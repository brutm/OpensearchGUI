using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using OpenSearchGUI.Models;

namespace OpenSearchGUI.Services;

public class ConnectionStorage
{
    private readonly string _filePath;

    public ConnectionStorage()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "OpenSearchGUI");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "connections.json");
    }

    public List<ConnectionInfo> Load()
    {
        if (!File.Exists(_filePath))
            return new List<ConnectionInfo>();
        try
        {
            var json = File.ReadAllText(_filePath);
            return JsonConvert.DeserializeObject<List<ConnectionInfo>>(json) ?? new();
        }
        catch
        {
            return new List<ConnectionInfo>();
        }
    }

    public void Save(IEnumerable<ConnectionInfo> connections)
    {
        var json = JsonConvert.SerializeObject(connections, Formatting.Indented);
        File.WriteAllText(_filePath, json);
    }
}
