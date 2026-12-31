using System;
using System.Collections.Generic;
using System.Numerics;

namespace PropTalk.Core;

/// <summary>
/// Un objet RP posé dans le monde : son modèle, sa position, et le texte
/// qui s'affiche quand on l'examine.
/// </summary>
[Serializable]
public class PlacedProp
{
    /// <summary>Identifiant stable, sert à retrouver l'objet entre deux sessions.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nom affiché dans l'infobulle / le menu clic droit (ex. "Une plume").</summary>
    public string Name { get; set; } = "Objet";

    /// <summary>
    /// Modèle de l'objet. On réutilise le système "ModelChara" du jeu :
    /// un identifiant de modèle de PNJ/monstre/objet. 0 = aucun (invisible).
    /// L'UI permettra plus tard de piocher dans une liste ; pour l'instant on
    /// saisit l'id à la main.
    /// </summary>
    public int ModelCharaId { get; set; } = 0;

    /// <summary>Zone (TerritoryType) où l'objet doit apparaître. 0 = partout.</summary>
    public uint Territory { get; set; } = 0;

    public float PosX { get; set; }
    public float PosY { get; set; }
    public float PosZ { get; set; }

    /// <summary>Rotation en radians autour de l'axe vertical.</summary>
    public float Rotation { get; set; }

    public float Scale { get; set; } = 1f;

    /// <summary>
    /// Les "pages" de dialogue. Clic droit -> on affiche la première,
    /// puis on avance page par page (comme un PNJ).
    /// </summary>
    public List<string> Pages { get; set; } = new();

    public Vector3 Position
    {
        get => new(PosX, PosY, PosZ);
        set { PosX = value.X; PosY = value.Y; PosZ = value.Z; }
    }
}
