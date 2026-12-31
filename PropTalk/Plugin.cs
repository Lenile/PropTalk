using Dalamud.Game.Command;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using PropTalk.Core;
using PropTalk.Windows;

namespace PropTalk;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider GameInterop { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/proptalk";
    private const string ShortCommandName = "/pt";

    public Configuration Configuration { get; }

    private readonly WindowSystem windowSystem = new("PropTalk");
    private readonly MainWindow mainWindow;
    private readonly AssetListService assets;
    private readonly AssetLibraryWindow assetLibrary;
    private readonly DialogueBubble bubble;
    private readonly NamePlateOverlay namePlates;
    private readonly ModelBvhCache bvhCache;
    private readonly PickerService picker;
    private readonly GizmoService gizmo;
    private readonly PropSpawner spawner;
    private readonly BgPropSpawner bgSpawner;
    private readonly PropManager manager;
    private readonly InteractionHandler interaction;
    private readonly InteractHook interactHook;
    private readonly PropTalkIpc ipc;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        spawner = new PropSpawner(Log, Framework, ObjectTable);
        bgSpawner = new BgPropSpawner(Log, Framework, DataManager);
        manager = new PropManager(Configuration, spawner, bgSpawner, ClientState, Log);
        bubble = new DialogueBubble(GameGui);
        namePlates = new NamePlateOverlay(() => manager.AllSpawnedIds, manager.FindProp, GameGui, bubble.Open);
        interaction = new InteractionHandler(spawner, ContextMenu, manager.FindProp, bubble.Open);
        interactHook = new InteractHook(GameInterop, spawner, manager.FindProp, bubble.Open, Log);
        ipc = new PropTalkIpc(PluginInterface, manager, Log);

        void ApplyModel(PlacedProp prop, string path)
        {
            prop.Kind = PropKind.BgObject;
            prop.ModelPath = path;
            Configuration.Save();
            manager.Refresh(prop);
        }

        bvhCache = new ModelBvhCache(DataManager, Log);
        picker = new PickerService(Log, bvhCache);

        gizmo = new GizmoService(Log, GameGui, manager.FindProp, prop =>
        {
            manager.UpdateTransform(prop);
            Configuration.Save();
            manager.NotifyLocalChanged();
        });

        assets = new AssetListService(Log, PluginInterface.GetPluginConfigDirectory());
        assetLibrary = new AssetLibraryWindow(assets, ApplyModel);
        windowSystem.AddWindow(assetLibrary);

        mainWindow = new MainWindow(Configuration, manager, bubble, ClientState, ObjectTable,
            assetLibrary.OpenFor,
            prop => picker.Start(path => ApplyModel(prop, path)),
            prop => gizmo.Toggle(prop.Id),
            id => gizmo.IsActiveFor(id));
        windowSystem.AddWindow(mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Ouvre PropTalk (poser/éditer des objets interactifs).",
        });
        CommandManager.AddHandler(ShortCommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Alias de /proptalk.",
        });

        PluginInterface.UiBuilder.Draw += OnDraw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleMainUi;
    }

    private void OnCommand(string command, string args) => ToggleMainUi();

    private void ToggleMainUi() => mainWindow.Toggle();

    private void OnDraw()
    {
        windowSystem.Draw();
        namePlates.Draw();
        bubble.Draw();
        picker.Draw();
        gizmo.Draw();
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= OnDraw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleMainUi;
        CommandManager.RemoveHandler(CommandName);
        CommandManager.RemoveHandler(ShortCommandName);
        windowSystem.RemoveAllWindows();

        ipc.Dispose();
        interactHook.Dispose();
        interaction.Dispose();
        manager.Dispose();
        spawner.Dispose();
        bgSpawner.Dispose();
        bvhCache.Dispose();
    }
}
