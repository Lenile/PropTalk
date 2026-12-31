using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace PropTalk.Core;

/// <summary>
/// Gizmo de translation 3D : dessine trois poignées fléchées (X rouge / Y vert / Z bleu)
/// au-dessus de l'objet actif, et permet de les attraper à la souris pour le déplacer le
/// long d'un axe, en direct. Déplacement calculé par "point le plus proche entre l'axe et
/// le rayon de la souris" (technique standard des gizmos). Axes alignés sur le monde.
/// </summary>
public unsafe class GizmoService
{
    private const float AxisLength = 1.0f;   // longueur de l'axe, en unités de jeu
    private const float GrabPixels = 12f;    // tolérance de clic autour de l'axe (px écran)

    private static readonly Vector3[] Axes = { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
    // Couleurs ImGui (ABGR) : X rouge, Y vert, Z bleu.
    private static readonly uint[] Colors = { 0xFF0000FF, 0xFF00FF00, 0xFFFF0000 };
    private static readonly uint[] ColorsHot = { 0xFF6699FF, 0xFF99FF99, 0xFFFFCC66 };
    private static readonly string[] Labels = { "X", "Y", "Z" };

    private readonly IPluginLog log;
    private readonly IGameGui gameGui;
    private readonly Func<Guid, PlacedProp?> resolve;
    private readonly Action<PlacedProp> onChanged;

    private Guid activeId = Guid.Empty;
    private int dragAxis = -1;       // -1 = pas de glisser
    private float dragStartS;        // paramètre le long de l'axe au début du glisser
    private Vector3 dragBasePos;     // position de l'objet au début du glisser

    public GizmoService(IPluginLog log, IGameGui gameGui, Func<Guid, PlacedProp?> resolve, Action<PlacedProp> onChanged)
    {
        this.log = log;
        this.gameGui = gameGui;
        this.resolve = resolve;
        this.onChanged = onChanged;
    }

    public bool IsActive => activeId != Guid.Empty;
    public bool IsActiveFor(Guid id) => activeId == id;

    public void Toggle(Guid id)
    {
        activeId = activeId == id ? Guid.Empty : id;
        dragAxis = -1;
    }

    public void Disable()
    {
        activeId = Guid.Empty;
        dragAxis = -1;
    }

    public void Draw()
    {
        if (!IsActive) return;

        try
        {
            var prop = resolve(activeId);
            if (prop == null) { Disable(); return; }

            var io = ImGui.GetIO();

            // Sortie du mode gizmo : clic droit ou Échap (quand on ne glisse pas).
            if (dragAxis < 0 && (ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsKeyDown(ImGuiKey.Escape)))
            {
                Disable();
                return;
            }

            var origin = new Vector3(prop.PosX, prop.PosY, prop.PosZ);
            if (!gameGui.WorldToScreen(origin, out var originScr))
                return; // objet derrière la caméra : rien à dessiner ce frame

            var mouse = io.MousePos;
            var dl = ImGui.GetForegroundDrawList();

            // Au-dessus d'une vraie fenêtre ImGui ? (ne pas viser à travers l'UI)
            var overWindow = ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);

            // Axe survolé (uniquement si on ne glisse pas déjà et qu'on n'est pas sur l'UI).
            var hoverAxis = -1;
            if (dragAxis < 0 && !overWindow)
            {
                var best = GrabPixels;
                for (var a = 0; a < 3; a++)
                {
                    if (!gameGui.WorldToScreen(origin + Axes[a] * AxisLength, out var tipScr)) continue;
                    var d = DistToSegment(mouse, originScr, tipScr);
                    if (d < best) { best = d; hoverAxis = a; }
                }
            }

            // Bloquer la caméra du jeu dès qu'on survole une poignée ou qu'on glisse : il faut
            // que WantCaptureMouse soit vrai AVANT le clic, sinon le jeu reçoit le clic (caméra).
            if (hoverAxis >= 0 || dragAxis >= 0)
                io.WantCaptureMouse = true;

            // Dessin des trois axes + poignées.
            for (var a = 0; a < 3; a++)
            {
                if (!gameGui.WorldToScreen(origin + Axes[a] * AxisLength, out var tipScr)) continue;
                var hot = a == dragAxis || a == hoverAxis;
                var col = hot ? ColorsHot[a] : Colors[a];
                dl.AddLine(originScr, tipScr, col, hot ? 3.5f : 2.5f);
                dl.AddCircleFilled(tipScr, hot ? 7f : 5f, col);
                dl.AddText(tipScr + new Vector2(6, -6), col, Labels[a]);
            }

            // Début du glisser.
            if (dragAxis < 0 && hoverAxis >= 0 && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                if (TryAxisParam(origin, Axes[hoverAxis], out var s0))
                {
                    dragAxis = hoverAxis;
                    dragStartS = s0;
                    dragBasePos = origin;
                }
            }

            // En cours de glisser.
            if (dragAxis >= 0)
            {
                io.WantCaptureMouse = true;
                if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
                {
                    if (TryAxisParam(dragBasePos, Axes[dragAxis], out var s))
                    {
                        var newPos = dragBasePos + Axes[dragAxis] * (s - dragStartS);
                        prop.PosX = newPos.X; prop.PosY = newPos.Y; prop.PosZ = newPos.Z;
                        onChanged(prop);
                    }
                }
                else
                {
                    dragAxis = -1; // relâché
                }
            }
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Gizmo a échoué.");
            dragAxis = -1;
        }
    }

    // Paramètre s le long de la droite (base + s*axis) du point le plus proche du rayon souris.
    private bool TryAxisParam(Vector3 basePos, Vector3 axis, out float s)
    {
        s = 0;
        var cam = CameraManager.Instance();
        if (cam == null || cam->CurrentCamera == null) return false;

        var ray = cam->CurrentCamera->ScreenPointToRay(ImGui.GetMousePos());
        Vector3 d1 = axis;                                   // unitaire
        Vector3 d2 = Vector3.Normalize((Vector3)ray.Direction);
        Vector3 p1 = basePos;
        Vector3 p2 = (Vector3)ray.Origin;
        Vector3 r = p1 - p2;

        float b = Vector3.Dot(d1, d2);
        float denom = 1f - b * b;                            // a=c=1 (d1,d2 unitaires)
        if (MathF.Abs(denom) < 1e-5f) return false;          // quasi parallèle

        float d = Vector3.Dot(d1, r);
        float e = Vector3.Dot(d2, r);
        s = (b * e - d) / denom;
        return true;
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var len2 = ab.LengthSquared();
        if (len2 < 1e-4f) return (p - a).Length();
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / len2, 0f, 1f);
        return (p - (a + ab * t)).Length();
    }
}
