using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace PropTalk.Core;

/// <summary>
/// Fait apparaître un objet de décor (BgObject) à partir d'un chemin de modèle .mdl.
/// Donne accès à TOUT le catalogue d'objets du jeu (méthode Stagehand), mais ces objets
/// ne sont pas ciblables nativement -> l'interaction se fait via le nom cliblable (overlay).
/// Recette calquée sur Stagehand (LiveObjectService.CreateBgObject / LiveBgObject.Dispose).
/// </summary>
public unsafe class BgPropSpawner : IDisposable
{
    // Flag de destruction (libère la mémoire auto-allouée), comme Stagehand.
    private const int DestroyFlagsFree = 1;

    private sealed class Entry
    {
        public Guid Id;
        public nint Ptr;
        public int Frames;
    }

    private readonly IPluginLog log;
    private readonly IFramework framework;
    private readonly IDataManager data;
    private readonly Dictionary<Guid, nint> spawned = new();
    private readonly List<Entry> pending = new();

    public BgPropSpawner(IPluginLog log, IFramework framework, IDataManager data)
    {
        this.log = log;
        this.framework = framework;
        this.data = data;
        framework.Update += OnUpdate;
    }

    public IReadOnlyDictionary<Guid, nint> Spawned => spawned;

    private bool Exists(string path)
    {
        try { return data.FileExists(path); }
        catch { return false; }
    }

    public void Spawn(PlacedProp prop)
    {
        if (spawned.ContainsKey(prop.Id)) return;
        var path = prop.ModelPath?.Trim() ?? "";
        if (path.Length == 0) { log.Warning("[PropTalk] Chemin de modèle vide."); return; }
        if (!Exists(path)) { log.Warning($"[PropTalk] Modèle introuvable dans les fichiers du jeu : {path}"); return; }

        try
        {
            BgObject* bg;
            Span<byte> pathBytes = stackalloc byte[Encoding.UTF8.GetByteCount(path) + 1];
            Encoding.UTF8.GetBytes(path, pathBytes);
            pathBytes[pathBytes.Length - 1] = 0;

            fixed (byte* pathPtr = pathBytes)
            fixed (byte* poolPtr = "PropTalk.BgObject\0"u8)
            {
                bg = BgObject.Create(pathPtr, poolPtr, null);
            }

            if (bg == null) { log.Warning($"[PropTalk] BgObject.Create a renvoyé null : {path}"); return; }

            bg->Position = new Vector3(prop.PosX, prop.PosY, prop.PosZ);
            bg->Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, prop.Rotation);
            bg->Scale = new Vector3(prop.Scale <= 0 ? 1f : prop.Scale);

            if (bg->ModelResourceHandle != null && bg->ModelResourceHandle->LoadState >= 7)
                bg->UpdateTransforms(false);

            spawned[prop.Id] = (nint)bg;
            pending.Add(new Entry { Id = prop.Id, Ptr = (nint)bg, Frames = 0 });
            log.Info($"[PropTalk] Objet (BgObject) '{prop.Name}' posé : {path}, pos=({prop.PosX:F1},{prop.PosY:F1},{prop.PosZ:F1}).");
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec du spawn BgObject.");
        }
    }

    // Le modèle charge en asynchrone : on applique les transforms une fois prêt.
    private void OnUpdate(IFramework _)
    {
        if (pending.Count == 0) return;
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var e = pending[i];
            if (!spawned.ContainsKey(e.Id)) { pending.RemoveAt(i); continue; }

            var bg = (BgObject*)e.Ptr;
            e.Frames++;
            if (bg->ModelResourceHandle != null && bg->ModelResourceHandle->LoadState >= 7)
            {
                bg->UpdateTransforms(false);
                pending.RemoveAt(i);
            }
            else if (e.Frames >= 600)
            {
                log.Warning($"[PropTalk] BgObject {e.Id} : modèle jamais chargé après 600 frames.");
                pending.RemoveAt(i);
            }
        }
    }

    /// <summary>Déplace/oriente/redimensionne l'objet de décor déjà spawné en temps réel.</summary>
    public void UpdateTransform(PlacedProp prop)
    {
        if (!spawned.TryGetValue(prop.Id, out var ptr)) return;
        try
        {
            var bg = (BgObject*)ptr;
            bg->Position = new Vector3(prop.PosX, prop.PosY, prop.PosZ);
            bg->Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, prop.Rotation);
            bg->Scale = new Vector3(prop.Scale <= 0 ? 1f : prop.Scale);
            if (bg->ModelResourceHandle != null && bg->ModelResourceHandle->LoadState >= 7)
                bg->UpdateTransforms(false);
        }
        catch (Exception ex) { log.Error(ex, "[PropTalk] UpdateTransform (décor) a échoué."); }
    }

    public void Despawn(Guid id)
    {
        if (!spawned.TryGetValue(id, out var ptr)) return;
        try
        {
            var bg = (BgObject*)ptr;
            bg->CleanupRender();
            bg->Dtor(DestroyFlagsFree);
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec de la destruction BgObject.");
        }
        spawned.Remove(id);
        pending.RemoveAll(p => p.Id == id);
    }

    public void DespawnAll()
    {
        foreach (var id in new List<Guid>(spawned.Keys)) Despawn(id);
    }

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        DespawnAll();
    }
}
