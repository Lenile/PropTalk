using System;
using System.Collections.Generic;
using System.Text;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using ObjectKind = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectKind;

namespace PropTalk.Core;

/// <summary>
/// Fait apparaître un objet ciblable en jeu : un acteur natif (BattleChara) avec un
/// modèle choisi et le flag "ciblable". Recette calquée sur le NativeNpcSpawner
/// d'UmbraSync (qui marche sur cette version de Dalamud) : le point clé est
/// CharacterSetup.SetupBNpc(0) juste après la création, sinon le modèle ne se construit
/// jamais (IsReadyToDraw reste false à l'infini) et rien n'apparaît.
/// Différence : ici on ACTIVE le flag ciblable (UmbraSync le retire pour son décor).
/// </summary>
public unsafe class PropSpawner : IDisposable
{
    private readonly IPluginLog log;
    private readonly IFramework framework;
    private readonly IObjectTable objectTable;
    // Guid -> index interne ClientObjectManager (sert à DeleteObjectByIndex).
    private readonly Dictionary<Guid, uint> spawned = new();
    // Guid -> index dans la table d'objets du jeu (celui que donne le menu clic droit / le ciblage).
    private readonly Dictionary<Guid, uint> tableIndexById = new();

    public PropSpawner(IPluginLog log, IFramework framework, IObjectTable objectTable)
    {
        this.log = log;
        this.framework = framework;
        this.objectTable = objectTable;
    }

    public IReadOnlyDictionary<Guid, uint> Spawned => spawned;

    // objectIndex = index de la table d'objets (celui du menu clic droit).
    public bool TryGetPropId(uint objectIndex, out Guid id)
    {
        foreach (var kv in tableIndexById)
            if (kv.Value == objectIndex) { id = kv.Key; return true; }
        id = Guid.Empty;
        return false;
    }

    /// <summary>Vrai si le pointeur GameObject correspond à un de nos objets (local ou distant).</summary>
    public bool IsOurObject(nint ptr, out Guid id)
    {
        var com = ClientObjectManager.Instance();
        if (com != null)
        {
            foreach (var kv in spawned)
            {
                var o = com->GetObjectByIndex((ushort)kv.Value);
                if (o != null && (nint)o == ptr) { id = kv.Key; return true; }
            }
        }
        id = Guid.Empty;
        return false;
    }

    public void Spawn(PlacedProp prop)
    {
        if (spawned.ContainsKey(prop.Id)) return;
        if (prop.ModelCharaId <= 0) { log.Warning($"[PropTalk] ModelChara invalide ({prop.ModelCharaId})."); return; }

        try
        {
            var com = ClientObjectManager.Instance();
            if (com == null) { log.Warning("[PropTalk] ClientObjectManager indisponible."); return; }

            var index = com->CreateBattleCharacter();
            if (index == 0xFFFFFFFF) { log.Warning("[PropTalk] CreateBattleCharacter a échoué (plus de slot libre)."); return; }

            var obj = com->GetObjectByIndex((ushort)index);
            if (obj == null)
            {
                log.Warning($"[PropTalk] GetObjectByIndex null pour {index}, slot libéré.");
                com->DeleteObjectByIndex((ushort)index, 0);
                return;
            }

            var bc = (BattleChara*)obj;

            // LE point clé : initialise l'acteur comme un PNJ de combat, sinon le modèle
            // ne se construit jamais et l'objet reste invisible.
            bc->Character.CharacterSetup.SetupBNpc(0);

            // Type "PNJ événementiel" : look PNJ (nom vert). Le clic droit déclenche
            // "interagir" (InteractWithObject) : on hooke cette fonction pour ouvrir notre
            // dialogue, comme quand on parle à un vrai PNJ.
            bc->Character.GameObject.ObjectKind = ObjectKind.EventNpc;

            // On veut pouvoir le cibler (UmbraSync fait l'inverse pour son décor).
            bc->Character.GameObject.TargetableStatus |= ObjectTargetableFlags.IsTargetable;

            var localPlayer = objectTable.LocalPlayer;
            if (localPlayer != null)
            {
                var player = (BattleChara*)localPlayer.Address;
                bc->Character.HomeWorld = player->Character.HomeWorld;
                bc->Character.CurrentWorld = player->Character.CurrentWorld;
            }

            bc->Character.GameObject.SetPosition(prop.PosX, prop.PosY, prop.PosZ);
            bc->Character.GameObject.SetRotation(prop.Rotation);

            // Modèle choisi (modèle "monstre"/objet).
            bc->Character.ModelContainer.ModelCharaId = prop.ModelCharaId;

            SetName(bc, string.IsNullOrWhiteSpace(prop.Name) ? "Objet" : prop.Name);

            // Index de table (pour le ciblage / menu clic droit) : différent de l'index interne.
            var handle = objectTable.CreateObjectReference((nint)bc);
            var tableIndex = handle != null ? (uint)handle.ObjectIndex : index;

            spawned[prop.Id] = index;
            tableIndexById[prop.Id] = tableIndex;
            log.Info($"[PropTalk] Objet '{prop.Name}' posé : index interne {index}, index table {tableIndex}, modèle {prop.ModelCharaId}, pos=({prop.PosX:F1},{prop.PosY:F1},{prop.PosZ:F1}). Attente du rendu.");

            DrawWhenReady((ushort)index, bc, 0);
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec du spawn.");
        }
    }

    // Attend que l'acteur soit prêt puis active son rendu. SetupBNpc rend ce feu vert
    // atteignable (avant, il ne venait jamais).
    private void DrawWhenReady(ushort objectIndex, BattleChara* bc, int attempt)
    {
        framework.RunOnTick(() =>
        {
            try
            {
                var com = ClientObjectManager.Instance();
                if (com == null) return;
                // L'acteur a pu être détruit entre deux ticks : ne touche au pointeur que
                // s'il occupe toujours son index.
                if (com->GetObjectByIndex(objectIndex) != (GameObject*)bc) return;

                if (bc->Character.GameObject.IsReadyToDraw())
                {
                    bc->Character.GameObject.EnableDraw();
                    var pos = bc->Character.GameObject.Position;
                    var hasDraw = bc->Character.GameObject.DrawObject != null;
                    log.Info($"[PropTalk] RENDU index {objectIndex} après {attempt} ticks. pos=({pos.X:F1},{pos.Y:F1},{pos.Z:F1}) drawObject={(hasDraw ? "OK" : "NULL")}");
                }
                else if (attempt >= 600)
                {
                    log.Warning($"[PropTalk] index {objectIndex} jamais prêt après {attempt} ticks — abandon.");
                }
                else
                {
                    DrawWhenReady(objectIndex, bc, attempt + 1);
                }
            }
            catch (Exception ex) { log.Error(ex, "[PropTalk] DrawWhenReady a échoué."); }
        });
    }

    /// <summary>Déplace/oriente l'acteur déjà spawné en temps réel (sans respawn).</summary>
    public void UpdateTransform(PlacedProp prop)
    {
        if (!spawned.TryGetValue(prop.Id, out var index)) return;
        try
        {
            var com = ClientObjectManager.Instance();
            if (com == null) return;
            var obj = com->GetObjectByIndex((ushort)index);
            if (obj == null) return;
            obj->SetPosition(prop.PosX, prop.PosY, prop.PosZ);
            obj->SetRotation(prop.Rotation);
        }
        catch (Exception ex) { log.Error(ex, "[PropTalk] UpdateTransform (créature) a échoué."); }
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
        tableIndexById.Remove(id);
    }

    public void DespawnAll()
    {
        foreach (var id in new List<Guid>(spawned.Keys)) Despawn(id);
    }

    private static void SetName(BattleChara* bc, string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name);
        var dst = bc->Character.GameObject.Name;
        int len = Math.Min(bytes.Length, dst.Length - 1);
        for (int i = 0; i < dst.Length; i++) dst[i] = 0;
        for (int i = 0; i < len; i++) dst[i] = bytes[i];
    }

    public void Dispose()
    {
        DespawnAll();
    }
}
