using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using PropTalk.Core;

namespace PropTalk;

/// <summary>
/// Expose les objets de PropTalk à d'autres plugins (p.ex. UmbraSync) pour la
/// synchronisation et la persistance partagée. Contrat détaillé dans INTEGRATION.md.
///
/// Résumé :
///  - PropTalk affiche et rend interactifs les objets (locaux ET distants).
///  - Le plugin de sync (Umbra) transporte/persiste les données et pousse les
///    objets des autres via ApplyRemoteProps ; il récupère les miens via
///    GetLocalProps et se réabonne à LocalPropsChanged.
/// </summary>
public sealed class PropTalkIpc : IDisposable
{
    public const int ApiVersionMajor = 1;

    private readonly PropManager manager;
    private readonly IPluginLog log;

    private readonly ICallGateProvider<int> apiVersion;
    private readonly ICallGateProvider<string> getLocalProps;
    private readonly ICallGateProvider<string, string, object?> applyRemoteProps;
    private readonly ICallGateProvider<string, object?> clearRemoteProps;
    private readonly ICallGateProvider<object?> clearAllRemoteProps;
    private readonly ICallGateProvider<object?> localPropsChanged;

    public PropTalkIpc(IDalamudPluginInterface pi, PropManager manager, IPluginLog log)
    {
        this.manager = manager;
        this.log = log;

        apiVersion = pi.GetIpcProvider<int>("PropTalk.ApiVersion");
        apiVersion.RegisterFunc(() => ApiVersionMajor);

        getLocalProps = pi.GetIpcProvider<string>("PropTalk.GetLocalProps");
        getLocalProps.RegisterFunc(GetLocalPropsJson);

        applyRemoteProps = pi.GetIpcProvider<string, string, object?>("PropTalk.ApplyRemoteProps");
        applyRemoteProps.RegisterAction(ApplyRemoteProps);

        clearRemoteProps = pi.GetIpcProvider<string, object?>("PropTalk.ClearRemoteProps");
        clearRemoteProps.RegisterAction(owner => manager.ClearRemoteProps(owner));

        clearAllRemoteProps = pi.GetIpcProvider<object?>("PropTalk.ClearAllRemoteProps");
        clearAllRemoteProps.RegisterAction(() => manager.ClearAllRemoteProps());

        localPropsChanged = pi.GetIpcProvider<object?>("PropTalk.LocalPropsChanged");

        manager.LocalPropsChanged += OnLocalChanged;
    }

    private void OnLocalChanged()
    {
        try { localPropsChanged.SendMessage(); }
        catch (Exception ex) { log.Error(ex, "[PropTalk] IPC LocalPropsChanged a échoué."); }
    }

    private string GetLocalPropsJson()
    {
        try
        {
            var dtos = manager.LocalProps.Select(PropDto.From).ToList();
            return JsonSerializer.Serialize(dtos);
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] IPC GetLocalProps a échoué.");
            return "[]";
        }
    }

    private void ApplyRemoteProps(string ownerId, string json)
    {
        try
        {
            var dtos = JsonSerializer.Deserialize<List<PropDto>>(json) ?? new List<PropDto>();
            var props = dtos.Select(d => d.ToProp()).ToList();
            manager.SetRemoteProps(ownerId, props);
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] IPC ApplyRemoteProps a échoué.");
        }
    }

    public void Dispose()
    {
        manager.LocalPropsChanged -= OnLocalChanged;
        apiVersion.UnregisterFunc();
        getLocalProps.UnregisterFunc();
        applyRemoteProps.UnregisterAction();
        clearRemoteProps.UnregisterAction();
        clearAllRemoteProps.UnregisterAction();
    }

    // DTO de transport (stable, découplé du modèle interne).
    private sealed class PropDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "Objet";
        public int Kind { get; set; }
        public int ModelCharaId { get; set; }
        public string ModelPath { get; set; } = "";
        public uint Territory { get; set; }
        public float PosX { get; set; }
        public float PosY { get; set; }
        public float PosZ { get; set; }
        public float Rotation { get; set; }
        public float Scale { get; set; } = 1f;
        public List<string> Pages { get; set; } = new();

        public static PropDto From(PlacedProp p) => new()
        {
            Id = p.Id.ToString(),
            Name = p.Name,
            Kind = (int)p.Kind,
            ModelCharaId = p.ModelCharaId,
            ModelPath = p.ModelPath,
            Territory = p.Territory,
            PosX = p.PosX,
            PosY = p.PosY,
            PosZ = p.PosZ,
            Rotation = p.Rotation,
            Scale = p.Scale,
            Pages = new List<string>(p.Pages),
        };

        public PlacedProp ToProp() => new()
        {
            Id = Guid.TryParse(Id, out var g) ? g : Guid.NewGuid(),
            Name = string.IsNullOrWhiteSpace(Name) ? "Objet" : Name,
            Kind = (PropKind)Kind,
            ModelCharaId = ModelCharaId,
            ModelPath = ModelPath ?? "",
            Territory = Territory,
            PosX = PosX,
            PosY = PosY,
            PosZ = PosZ,
            Rotation = Rotation,
            Scale = Scale <= 0 ? 1f : Scale,
            Pages = Pages ?? new List<string>(),
        };
    }
}
