using System;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using PropTalk.Core;

namespace PropTalk;

/// <summary>
/// Hooke l'interaction du jeu (TargetSystem.InteractWithObject) : quand le joueur
/// interagit avec un de nos objets (clic droit / touche d'interaction), on ouvre la
/// boîte de dialogue au lieu de laisser le jeu tenter un événement serveur inexistant.
/// </summary>
public sealed unsafe class InteractHook : IDisposable
{
    private delegate ulong InteractDelegate(TargetSystem* self, GameObject* obj, bool checkLineOfSight);

    private readonly Hook<InteractDelegate>? hook;
    private readonly PropSpawner spawner;
    private readonly Func<Guid, PlacedProp?> resolve;
    private readonly Action<PlacedProp> open;
    private readonly IPluginLog log;

    public InteractHook(IGameInteropProvider interop, PropSpawner spawner,
                        Func<Guid, PlacedProp?> resolve, Action<PlacedProp> open, IPluginLog log)
    {
        this.spawner = spawner;
        this.resolve = resolve;
        this.open = open;
        this.log = log;

        try
        {
            var addr = (nint)TargetSystem.Addresses.InteractWithObject.Value;
            hook = interop.HookFromAddress<InteractDelegate>(addr, Detour);
            hook.Enable();
            log.Info("[PropTalk] Hook d'interaction activé.");
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Impossible de hooker InteractWithObject.");
        }
    }

    private ulong Detour(TargetSystem* self, GameObject* obj, bool checkLineOfSight)
    {
        try
        {
            if (obj != null && spawner.IsOurObject((nint)obj, out var id))
            {
                var prop = resolve(id);
                if (prop != null)
                {
                    open(prop);
                    return 0; // on gère l'interaction nous-mêmes
                }
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Detour d'interaction a échoué.");
        }

        return hook!.Original(self, obj, checkLineOfSight);
    }

    public void Dispose() => hook?.Dispose();
}
