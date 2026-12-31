using System;
using System.Collections.Generic;
using System.Numerics;

namespace PropTalk.Core;

/// <summary>Type de rendu d'un objet posé.</summary>
public enum PropKind
{
    /// <summary>Acteur (BattleChara) via un ModelChara : ciblable nativement. Catalogue créatures/PNJ.</summary>
    Creature = 0,
    /// <summary>Objet de décor (BgObject) via un chemin .mdl : tout le catalogue d'objets, non ciblable nativement.</summary>
    BgObject = 1,
}

/// <summary>
/// Un objet RP posé dans le monde : son modèle, sa position, et le texte
/// qui s'affiche quand on l'examine.
/// </summary>
[Serializable]
public class PlacedProp
{
    /// <summary>Identifiant stable, sert à retrouver l'objet entre deux sessions.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nom affiché au-dessus de l'objet et en en-tête du dialogue.</summary>
    public string Name { get; set; } = "Objet";

    /// <summary>Comment l'objet est rendu : créature (ModelChara) ou objet de décor (.mdl).</summary>
    public PropKind Kind { get; set; } = PropKind.Creature;

    /// <summary>
    /// Pour Kind=Creature : id ModelChara (créature/PNJ/objet). 0 = invisible.
    /// </summary>
    public int ModelCharaId { get; set; } = 0;

    /// <summary>
    /// Pour Kind=BgObject : chemin du modèle dans les fichiers du jeu
    /// (ex. "bgcommon/hou/indoor/general/0401/bgparts/fun_b0_m0401.mdl").
    /// </summary>
    public string ModelPath { get; set; } = "";

    /// <summary>Zone (TerritoryType) où l'objet doit apparaître. 0 = partout.</summary>
    public uint Territory { get; set; } = 0;

    public float PosX { get; set; }
    public float PosY { get; set; }
    public float PosZ { get; set; }

    /// <summary>Rotation en radians autour de l'axe vertical.</summary>
    public float Rotation { get; set; }

    public float Scale { get; set; } = 1f;

    /// <summary>
    /// Les "pages" de dialogue. On affiche la première, puis on avance page par page.
    /// </summary>
    public List<string> Pages { get; set; } = new();

    public Vector3 Position
    {
        get => new(PosX, PosY, PosZ);
        set { PosX = value.X; PosY = value.Y; PosZ = value.Z; }
    }
}
