using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using CommonMath = FFXIVClientStructs.FFXIV.Common.Math;
using SceneObject = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Object;

namespace PropTalk.Core;

/// <summary>
/// Pipette : mode de sélection d'objet dans le monde. Lance un rayon depuis la caméra
/// à travers le curseur, parcourt la scène, et sur clic copie le chemin .mdl de l'objet
/// visé. Couche 1 : hit-test par sphère englobante (API éprouvée de Stagehand). La
/// précision maillage (ray-triangle) viendra par-dessus.
/// </summary>
public unsafe class PickerService
{
    private readonly IPluginLog log;
    private readonly ModelBvhCache bvh;
    private Action<string>? onPicked;

    public bool IsPicking { get; private set; }

    public PickerService(IPluginLog log, ModelBvhCache bvh)
    {
        this.log = log;
        this.bvh = bvh;
    }

    public void Start(Action<string> picked)
    {
        onPicked = picked;
        IsPicking = true;
    }

    public void Cancel()
    {
        IsPicking = false;
        onPicked = null;
        bvh.Clear(); // libère les BVH construits pendant la session de visée
    }

    /// <summary>À appeler chaque frame (UiBuilder.Draw).</summary>
    public void Draw()
    {
        if (!IsPicking) return;

        try
        {
            var io = ImGui.GetIO();

            // Annulation : Échap ou clic droit.
            if (ImGui.IsKeyDown(ImGuiKey.Escape) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                Cancel();
                return;
            }

            // Ne pas viser à travers une fenêtre ImGui.
            if (ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
                && !ImGui.IsWindowHovered())
                return;

            var cam = CameraManager.Instance();
            var world = World.Instance();
            if (cam == null || world == null || cam->CurrentCamera == null) return;

            var ray = cam->CurrentCamera->ScreenPointToRay(io.MousePos);

            // Deux candidats : maillage précis (prioritaire) et sphère englobante (secours).
            var nearP = float.MaxValue; SceneObject* hitP = null;
            var nearS = float.MaxValue; SceneObject* hitS = null;
            Recurse((SceneObject*)world, ray, ref nearP, ref hitP, ref nearS, ref hitS);

            var precise = hitP != null;
            var hit = precise ? hitP : hitS;
            if (hit == null) return;

            var bg = (BgObject*)hit;
            var path = bg->ModelResourceHandle != null ? bg->ModelResourceHandle->FileName.ToString() : "";

            io.WantCaptureMouse = true;
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(string.IsNullOrEmpty(path) ? "(objet sans chemin)" : path);
            ImGui.TextDisabled(precise ? "visée précise (maillage)" : "visée approximative (sphère)");
            ImGui.TextDisabled("Clic gauche = copier  ·  clic droit / Échap = annuler");
            ImGui.EndTooltip();

            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !string.IsNullOrEmpty(path))
            {
                var cb = onPicked;
                Cancel();
                cb?.Invoke(path);
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Pipette a échoué.");
            Cancel();
        }
    }

    private void Recurse(SceneObject* obj, Ray ray,
        ref float nearP, ref SceneObject* hitP,
        ref float nearS, ref SceneObject* hitS)
    {
        if (obj == null) return;

        if (obj->GetObjectType() == ObjectType.BgObject)
        {
            var draw = (DrawObject*)obj;
            var bg = (BgObject*)obj;
            // Accéder aux bornes d'un BgObject non chargé provoque un crash : on garde-fou.
            if (bg->ModelResourceHandle != null && bg->ModelResourceHandle->LoadState >= 7)
            {
                var name = bg->ModelResourceHandle->FileName.ToString();
                if (!name.Contains("lightshaft", StringComparison.Ordinal))
                {
                    // Broadphase : sphère englobante. Sert aussi de secours si le maillage
                    // n'est pas exploitable.
                    CommonMath.SphereBounds sphere;
                    if (draw->ComputeSphereBounds(&sphere)->IntersectsRay(ray, out var spherePoint))
                    {
                        var dsS = ((Vector3)spherePoint - (Vector3)ray.Origin).LengthSquared();
                        if (dsS < nearS) { nearS = dsS; hitS = obj; }

                        // Précision maillage : on passe le rayon en espace local de l'objet
                        // puis on teste contre le BVH du .mdl.
                        var m = Matrix4x4.CreateScale(obj->Scale)
                              * Matrix4x4.CreateFromQuaternion(obj->Rotation)
                              * Matrix4x4.CreateTranslation(obj->Position);
                        if (Matrix4x4.Invert(m, out var inv))
                        {
                            var ls = Vector3.Transform((Vector3)ray.Origin, inv);
                            var ld = Vector3.TransformNormal((Vector3)ray.Direction, inv);
                            if (bvh.TryIntersect(name, ls, ld, out var local))
                            {
                                var world = Vector3.Transform(local, m);
                                var dsP = (world - (Vector3)ray.Origin).LengthSquared();
                                if (dsP < nearP) { nearP = dsP; hitP = obj; }
                            }
                        }
                    }
                }
            }
        }

        foreach (var child in obj->ChildObjects)
            Recurse(child, ray, ref nearP, ref hitP, ref nearS, ref hitS);
    }
}
