using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace PropTalk.Core;

/// <summary>
/// ============================================================================
///  ZONE À VALIDER EN PREMIER (code natif, susceptible de casser à la compil)
/// ============================================================================
/// Spawn d'un objet visible côté client, SANS dépendre de Brio/StageEnd.
/// On réutilise la mécanique du jeu : ClientObjectManager crée un acteur,
/// on lui met un modèle (ModelCharaId) et on le place.
///
/// C'est la partie la plus sensible aux versions de FFXIVClientStructs.
/// Si ça ne compile pas :
///   - vérifier le namespace de ClientObjectManager (Object vs Character),
///   - vérifier la signature de CreateBattleCharacter(),
///   - regarder comment Brio (open source, MIT) fait dans sa version actuelle.
/// Tout est isolé ici pour qu'on itère sans toucher au reste du plugin.
/// </summary>
public unsafe class PropSpawner : IDisposable
{
    private readonly IPluginLog log;

    // Associe chaque objet posé (Guid) à l'index de l'acteur spawné en jeu.
    private readonly Dictionary<Guid, uint> spawned = new();

    public PropSpawner(IPluginLog log) => this.log = log;

    /// <summary>Index d'acteur -> Guid de l'objet (pour retrouver l'objet ciblé au clic droit).</summary>
    public IReadOnlyDictionary<Guid, uint> Spawned => spawned;

    public bool TryGetPropId(uint objectIndex, out Guid id)
    {
        foreach (var kv in spawned)
        {
            if (kv.Value == objectIndex) { id = kv.Key; return true; }
        }
        id = Guid.Empty;
        return false;
    }

    public void Spawn(PlacedProp prop)
    {
        if (spawned.ContainsKey(prop.Id)) return;
        if (prop.ModelCharaId <= 0) return; // modèle non défini -> rien à afficher

        try
        {
            var com = ClientObjectManager.Instance();
            if (com == null) { log.Warning("[PropTalk] ClientObjectManager indisponible."); return; }

            var index = com->CreateBattleCharacter();
            if (index == 0xFFFFFFFF)
            {
                log.Warning("[PropTalk] CreateBattleCharacter a échoué (plus de slots ?).");
                return;
            }

            var obj = com->GetObjectByIndex((ushort)index);
            if (obj == null)
            {
                log.Warning($"[PropTalk] Objet {index} introuvable après création.");
                return;
            }

            obj->SetPosition(prop.PosX, prop.PosY, prop.PosZ);
            obj->SetRotation(prop.Rotation);
            obj->Scale = prop.Scale;

            var chara = (Character*)obj;
            chara->CharacterData.ModelCharaId = prop.ModelCharaId;

            obj->EnableDraw();

            spawned[prop.Id] = index;
            log.Info($"[PropTalk] Objet '{prop.Name}' spawné (index {index}, modèle {prop.ModelCharaId}).");
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec du spawn — c'est la partie à valider/ajuster.");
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
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec du despawn.");
        }
        spawned.Remove(id);
    }

    public void DespawnAll()
    {
        foreach (var id in new List<Guid>(spawned.Keys))
            Despawn(id);
    }

    public void Dispose() => DespawnAll();
}
