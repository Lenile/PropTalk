using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Plugin.Services;
using Lumina.Data.Files;

namespace PropTalk.Core;

/// <summary>
/// Cache paresseux de BVH par chemin de modèle, pour le test de rayon précis de la pipette.
/// Autonome : charge le .mdl via IDataManager (pas de dépendance Penumbra). Construit le BVH
/// à la première demande (sur le thread courant) et le réutilise. Un échec (format de position
/// non géré, modèle redirigé par un mod, etc.) est mis en cache comme "null" -> on retombe
/// alors sur la sphère englobante.
/// </summary>
public sealed class ModelBvhCache : IDisposable
{
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly Dictionary<string, StaticBvh?> cache = new();

    public ModelBvhCache(IDataManager data, IPluginLog log)
    {
        this.data = data;
        this.log = log;
    }

    public bool TryIntersect(string path, Vector3 localStart, Vector3 localDir, out Vector3 point)
    {
        point = Vector3.Zero;
        var bvh = Get(path);
        if (bvh == null) return false;
        try
        {
            return bvh.IntersectsRay(localStart, localDir, out point, out _);
        }
        catch (Exception ex)
        {
            log.Error(ex, $"[PropTalk] Intersection BVH échouée : {path}");
            return false;
        }
    }

    private StaticBvh? Get(string path)
    {
        if (cache.TryGetValue(path, out var existing)) return existing;

        StaticBvh? bvh = null;
        try
        {
            if (data.FileExists(path))
            {
                var mdl = data.GetFile<MdlFile>(path);
                if (mdl != null) bvh = new StaticBvh(mdl);
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, $"[PropTalk] Construction BVH échouée : {path}");
            bvh = null;
        }

        cache[path] = bvh; // on met null en cache aussi, pour ne pas retenter chaque frame
        return bvh;
    }

    /// <summary>Vide le cache (fin de session de pipette / changement de zone).</summary>
    public void Clear()
    {
        foreach (var b in cache.Values) b?.Dispose();
        cache.Clear();
    }

    public void Dispose() => Clear();
}
