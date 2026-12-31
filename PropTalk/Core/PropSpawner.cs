using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace PropTalk.Core;

/// <summary>
/// Fait apparaître un objet ciblable en jeu (pas du décor) : un acteur de type
/// EventNpc avec un modèle choisi et le flag "ciblable". Le rendu est activé
/// seulement quand l'acteur est prêt à dessiner (sinon rien n'apparaît).
/// Version instrumentée : logs détaillés à chaque étape pour diagnostic.
/// </summary>
public unsafe class PropSpawner : IDisposable
{
    private sealed class Pending
    {
        public Guid Id;
        public uint Index;
        public int Frames;
        public bool Drawn;
    }

    private readonly IPluginLog log;
    private readonly IFramework framework;
    private readonly Dictionary<Guid, uint> spawned = new();
    private readonly List<Pending> pendingDraw = new();

    public PropSpawner(IPluginLog log, IFramework framework)
    {
        this.log = log;
        this.framework = framework;
        framework.Update += OnUpdate;
    }

    public IReadOnlyDictionary<Guid, uint> Spawned => spawned;

    public bool TryGetPropId(uint objectIndex, out Guid id)
    {
        foreach (var kv in spawned)
            if (kv.Value == objectIndex) { id = kv.Key; return true; }
        id = Guid.Empty;
        return false;
    }

    private void OnUpdate(IFramework _)
    {
        if (pendingDraw.Count == 0) return;
        var com = ClientObjectManager.Instance();
        if (com == null) return;

        for (var i = pendingDraw.Count - 1; i >= 0; i--)
        {
            var p = pendingDraw[i];
            var obj = com->GetObjectByIndex((ushort)p.Index);
            if (obj == null)
            {
                log.Warning($"[PropTalk] L'objet index {p.Index} a disparu de la table avant d'être dessiné (frame {p.Frames}).");
                pendingDraw.RemoveAt(i);
                continue;
            }

            p.Frames++;
            var ready = obj->IsReadyToDraw();

            // Log périodique tant qu'on attend.
            if (!ready && (p.Frames == 1 || p.Frames % 60 == 0))
                log.Info($"[PropTalk] index {p.Index} : pas encore prêt à dessiner (frame {p.Frames}).");

            if (ready)
            {
                obj->RenderFlags = 0;
                obj->EnableDraw();
                p.Drawn = true;
                var pos = obj->Position;
                var hasDraw = obj->DrawObject != null;
                log.Info($"[PropTalk] RENDU ACTIVÉ index {p.Index} après {p.Frames} frames. pos=({pos.X:F1},{pos.Y:F1},{pos.Z:F1}) kind={obj->ObjectKind} targetable={(uint)obj->TargetableStatus} drawObject={(hasDraw ? "OK" : "NULL")}");
                pendingDraw.RemoveAt(i);
                continue;
            }

            // Abandon après ~5 s (300 frames) : on saura que le modèle ne se construit jamais.
            if (p.Frames >= 300)
            {
                log.Warning($"[PropTalk] index {p.Index} : jamais prêt à dessiner après {p.Frames} frames — j'abandonne le rendu pour celui-ci.");
                pendingDraw.RemoveAt(i);
            }
        }
    }

    public void Spawn(PlacedProp prop)
    {
        if (spawned.ContainsKey(prop.Id)) return;
        if (prop.ModelCharaId <= 0) { log.Warning($"[PropTalk] ModelChara invalide ({prop.ModelCharaId})."); return; }

        try
        {
            var com = ClientObjectManager.Instance();
            if (com == null) { log.Warning("[PropTalk] ClientObjectManager indisponible."); return; }

            // 0xFFFFFFFF = le jeu choisit lui-même un slot libre (passer 0 forçait le slot
            // 0, réservé/occupé — c'était probablement pourquoi rien n'apparaissait).
            var index = com->CreateBattleCharacter(0xFFFFFFFF);
            log.Info($"[PropTalk] CreateBattleCharacter a renvoyé index = {index}.");
            if (index == 0xFFFFFFFF) { log.Warning("[PropTalk] CreateBattleCharacter a échoué (plus de slot libre ?)."); return; }

            var obj = com->GetObjectByIndex((ushort)index);
            if (obj == null) { log.Warning($"[PropTalk] Objet {index} introuvable juste après création."); return; }

            obj->SetPosition(prop.PosX, prop.PosY, prop.PosZ);
            obj->SetRotation(prop.Rotation);
            obj->Scale = prop.Scale;

            // Type "PNJ à qui on parle" (pour que le curseur puisse le cibler).
            obj->ObjectKind = ObjectKind.EventNpc;
            obj->TargetableStatus = (ObjectTargetableFlags)1;
            obj->RenderFlags = 0;

            // Modèle choisi.
            var chara = (Character*)obj;
            chara->ModelContainer.ModelCharaId = prop.ModelCharaId;

            var pos = obj->Position;
            spawned[prop.Id] = index;
            pendingDraw.Add(new Pending { Id = prop.Id, Index = index, Frames = 0, Drawn = false });
            log.Info($"[PropTalk] Objet '{prop.Name}' posé : index {index}, modèle {prop.ModelCharaId}, pos=({pos.X:F1},{pos.Y:F1},{pos.Z:F1}). En attente de rendu.");
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec du spawn.");
        }
    }

    public void Despawn(Guid id)
    {
        if (!spawned.TryGetValue(id, out var index)) return;
        try
        {
            var com = ClientObjectManager.Instance();
            if (com != null) com->DeleteObjectByIndex((ushort)index, 0);
        }
        catch (Exception ex) { log.Error(ex, "[PropTalk] Échec du despawn."); }
        spawned.Remove(id);
        pendingDraw.RemoveAll(p => p.Id == id);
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
