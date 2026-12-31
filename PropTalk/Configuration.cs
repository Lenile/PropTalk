using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using PropTalk.Core;

namespace PropTalk;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    /// <summary>Tous les objets posés par l'utilisateur.</summary>
    public List<PlacedProp> Props { get; set; } = new();

    /// <summary>Rayon (en mètres) dans lequel on peut examiner un objet sans le cibler.</summary>
    public float InteractRange { get; set; } = 3.0f;

    /// <summary>Afficher un petit marqueur au-dessus des objets examinables.</summary>
    public bool ShowMarkers { get; set; } = true;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
