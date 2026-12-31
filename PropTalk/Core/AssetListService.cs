using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Dalamud.Plugin.Services;

namespace PropTalk.Core;

/// <summary>
/// Télécharge (une fois, puis cache) la liste des chemins de modèles du jeu depuis la base
/// communautaire ResLogger2, la filtre aux .mdl, et construit un arbre navigable + une
/// recherche. Indépendant de tout autre plugin.
/// </summary>
public class AssetListService
{
    public enum State { Idle, Loading, Ready, Error }

    private const string Url = "https://rl2.perchbird.dev/download/export/CurrentPathList.gz";

    /// <summary>Un dossier de l'arbre d'assets.</summary>
    public sealed class Folder
    {
        public string Name = "";
        public SortedDictionary<string, Folder> Subs = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Files = new(); // chemins .mdl complets
    }

    private readonly IPluginLog log;
    private readonly string cachePath;

    private List<string> mdl = new();
    private Folder root = new();

    public State Status { get; private set; } = State.Idle;
    public string? Error { get; private set; }
    public int Count => mdl.Count;
    public Folder Root => root;

    public AssetListService(IPluginLog log, string configDir)
    {
        this.log = log;
        try { Directory.CreateDirectory(configDir); } catch { /* ignore */ }
        cachePath = Path.Combine(configDir, "mdl_paths.txt");
    }

    public void EnsureLoaded()
    {
        if (Status is State.Loading or State.Ready) return;
        Status = State.Loading;
        Task.Run(() => LoadAsync(false));
    }

    public void ForceRefresh()
    {
        if (Status == State.Loading) return;
        Status = State.Loading;
        Task.Run(() => LoadAsync(true));
    }

    private async Task LoadAsync(bool force)
    {
        try
        {
            List<string> list;
            if (!force && File.Exists(cachePath))
            {
                list = (await File.ReadAllLinesAsync(cachePath)).ToList();
                log.Info($"[PropTalk] Liste d'assets chargée du cache : {list.Count} modèles.");
            }
            else
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
                using var stream = await http.GetStreamAsync(Url);
                using var gz = new GZipStream(stream, CompressionMode.Decompress);
                using var reader = new StreamReader(gz);
                list = new List<string>();
                string? line;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    line = line.Trim();
                    if (line.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase))
                        list.Add(line);
                }
                list.Sort(StringComparer.OrdinalIgnoreCase);
                try { await File.WriteAllLinesAsync(cachePath, list); } catch { /* cache best-effort */ }
                log.Info($"[PropTalk] Liste d'assets téléchargée : {list.Count} modèles.");
            }

            var tree = BuildTree(list);
            mdl = list;
            root = tree;
            Status = State.Ready;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Status = State.Error;
            log.Error(ex, "[PropTalk] Échec du chargement de la liste d'assets.");
        }
    }

    private static Folder BuildTree(List<string> paths)
    {
        var root = new Folder();
        foreach (var path in paths)
        {
            var parts = path.Split('/');
            var cur = root;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var seg = parts[i];
                if (!cur.Subs.TryGetValue(seg, out var next))
                {
                    next = new Folder { Name = seg };
                    cur.Subs[seg] = next;
                }
                cur = next;
            }
            cur.Files.Add(path);
        }
        return root;
    }

    /// <summary>Recherche plate (tous les termes doivent matcher), jusqu'à max résultats.</summary>
    public IEnumerable<string> Search(string filter, int max)
    {
        var src = mdl;
        if (src.Count == 0) yield break;

        if (string.IsNullOrWhiteSpace(filter))
        {
            for (var i = 0; i < src.Count && i < max; i++) yield return src[i];
            yield break;
        }

        var terms = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var n = 0;
        foreach (var p in src)
        {
            var ok = true;
            foreach (var t in terms)
                if (p.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) { ok = false; break; }
            if (!ok) continue;
            yield return p;
            if (++n >= max) yield break;
        }
    }
}
