using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Bindings.ImGuizmo;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using ControlCamera = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager;

namespace PropTalk.Core;

/// <summary>
/// Gizmo de déplacement façon housing (ImGuizmo) : translation 3 axes + rotation en lacet
/// (autour de Y), manipulables directement dans le monde, en direct. Calqué sur le gizmo
/// housing d'UmbraSync/BDTH (mêmes matrices caméra + patch de projection).
/// La rotation reste un lacet unique (cohérent avec tout PropTalk).
/// </summary>
public unsafe class GizmoService
{
    private const ImGuiWindowFlags OverlayFlags =
        ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings |
        ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoInputs |
        ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBackground |
        ImGuiWindowFlags.NoNav;

    private readonly IPluginLog log;
    private readonly Func<Guid, PlacedProp?> resolve;
    private readonly Action<PlacedProp> onChanged;

    private Guid activeId = Guid.Empty;
    private Vector3 gizmoScale = Vector3.One;

    public GizmoService(IPluginLog log, IGameGui gameGui, Func<Guid, PlacedProp?> resolve, Action<PlacedProp> onChanged)
    {
        this.log = log;
        this.resolve = resolve;
        this.onChanged = onChanged;
    }

    public bool IsActive => activeId != Guid.Empty;
    public bool IsActiveFor(Guid id) => activeId == id;

    public void Toggle(Guid id) => activeId = activeId == id ? Guid.Empty : id;
    public void Disable() => activeId = Guid.Empty;

    public void Draw()
    {
        if (!IsActive) return;

        try
        {
            var prop = resolve(activeId);
            if (prop == null) { Disable(); return; }

            // Sortie du mode gizmo : clic droit / Échap quand on ne manipule pas.
            if (!ImGuizmo.IsUsing() &&
                (ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsKeyDown(ImGuiKey.Escape)))
            {
                Disable();
                return;
            }

            if (!TryGetProjections(out var view, out var projection, out var cameraPosition))
                return;

            var vp = ImGui.GetMainViewport();
            ImGuiHelpers.ForceNextWindowMainViewport();
            ImGui.SetNextWindowPos(vp.Pos);
            ImGui.SetNextWindowSize(vp.Size);
            ImGui.Begin("##proptalk-gizmo-overlay", OverlayFlags);

            var pos = ImGui.GetWindowPos();
            var size = ImGui.GetIO().DisplaySize;

            ImGuizmo.BeginFrame();
            ImGuizmo.SetDrawlist();
            ImGuizmo.SetOrthographic(false);
            ImGuizmo.Enable(true);
            ImGuizmo.SetRect(pos.X, pos.Y, size.X, size.Y);

            var position = new Vector3(prop.PosX, prop.PosY, prop.PosZ);
            var distance = MathF.Max(Vector3.Distance(cameraPosition, position), 0.1f);
            ImGuizmo.SetGizmoSizeClipSpace(Math.Clamp(1.5f / distance, 0.02f, 0.07f));

            // Compose la matrice depuis position / lacet / échelle.
            var translation = position;
            var euler = new Vector3(0f, prop.Rotation * (180f / MathF.PI), 0f);
            var matrix = Matrix4x4.Identity;
            ImGuizmo.RecomposeMatrixFromComponents(ref translation.X, ref euler.X, ref gizmoScale.X, ref matrix.M11);

            var snap = Vector3.Zero;
            var modified = Manipulate(ref view.M11, ref projection.M11,
                ImGuizmoOperation.Translate | ImGuizmoOperation.RotateY,
                ImGuizmoMode.Local, ref matrix.M11, ref snap.X);

            if (modified)
            {
                prop.PosX = matrix.M41;
                prop.PosY = matrix.M42;
                prop.PosZ = matrix.M43;
                prop.Rotation = MathF.Atan2(matrix.M31, matrix.M33);
                onChanged(prop);
            }

            ImGui.End();
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Gizmo a échoué.");
        }
    }

    private static unsafe bool Manipulate(ref float view, ref float projection,
        ImGuizmoOperation op, ImGuizmoMode mode, ref float matrix, ref float snap)
    {
        fixed (float* v = &view, p = &projection, m = &matrix, s = &snap)
        {
            return ImGuizmo.Manipulate(v, p, op, mode, m, null, s, null, null);
        }
    }

    // Matrices vue/projection de la caméra active, avec le patch de projection housing.
    private static unsafe bool TryGetProjections(out Matrix4x4 view, out Matrix4x4 projection, out Vector3 cameraPosition)
    {
        view = default;
        projection = default;
        cameraPosition = default;

        var manager = ControlCamera.Instance();
        if (manager == null) return false;
        var active = manager->GetActiveCamera();
        if (active == null) return false;

        var sceneCamera = &active->CameraBase.SceneCamera;
        var renderCamera = sceneCamera->RenderCamera;
        if (renderCamera == null) return false;

        view = sceneCamera->ViewMatrix;
        projection = renderCamera->ProjectionMatrix;

        float far = renderCamera->FarPlane;
        float near = renderCamera->NearPlane;
        projection.M43 = -(far / (far - near) * near);
        projection.M33 = -((far + near) / (far - near));
        view.M44 = 1f;

        cameraPosition = new Vector3(sceneCamera->Position.X, sceneCamera->Position.Y, sceneCamera->Position.Z);
        return true;
    }
}
