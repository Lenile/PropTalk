# Prochaine étape : moteur d'objets BgObject (hybride)

État actuel : **v0.2.4.0** — objets créés via BattleChara + ModelChara (créatures/PNJ),
ciblables, interaction (hook InteractWithObject) qui ouvre la boîte de dialogue, nom
dessiné en overlay. Ça marche. Ne rien casser de ça.

## Décision

**Hybride** : chaque objet posé a un **type** :
- `Creature` — l'actuel (BattleChara + ModelChara), ciblable nativement.
- `BgObject` — n'importe quel modèle `.mdl` du jeu (méthode Stagehand), **non ciblable**
  nativement → interaction maison.

Bibliothèque : **pas** de catalogue rangé. On fait comme Stagehand (explorateur de
fichiers brut du jeu, ou coller un chemin `.mdl`). Les utilisateurs connaissent déjà
Stagehand.

## Recette BgObject (vérifiée dans Stagehand : Live/LiveObjectService.cs + LiveBgObject.cs)

Namespace : `FFXIVClientStructs.FFXIV.Client.Graphics.Scene.BgObject`.

Création :
- vérifier que le modèle existe : `IDataManager.FileExists(modelGamePath)` (try/catch).
- path -> bytes UTF8 + \0 ; `fixed` sur les bytes et sur un nom de pool (ex `"PropTalk.BgObject\0"u8`).
- `bgObject = BgObject.Create(pathPtr, poolPtr, null);` (null = 3e param).
- si null -> échec.
- `bgObject->Position = position;` (Vector3)
- `bgObject->Rotation = rotation;` (**Quaternion** ; depuis notre float Y : `Quaternion.CreateFromAxisAngle(Vector3.UnitY, rot)`)
- `bgObject->Scale = scale;` (Vector3)
- si `bgObject->ModelResourceHandle != null && bgObject->ModelResourceHandle->LoadState >= 7` -> `bgObject->UpdateTransforms(false);`
  (sinon le modèle charge encore : re-tenter l'UpdateTransforms sur quelques ticks, comme le DrawWhenReady des acteurs.)

Destruction (IMPORTANT, sinon crash/fuite) :
- `bgObject->CleanupRender();`
- `bgObject->Dtor(DestroyFlagsFree);` (flags de libération ; voir LiveDrawObject de Stagehand pour la valeur exacte — `DestroyFlagsFree`).

Cycle de vie : même logique que les acteurs — despawn tout au changement de zone, respawn
les objets de la zone (local + distant). Garder un registre séparé BgObject (pointeurs)
du registre BattleChara.

## Modèle de données

`PlacedProp` : ajouter
- `PropKind Kind` (enum : Creature | BgObject), défaut Creature.
- `string ModelPath` (pour BgObject). Garder `ModelCharaId` pour Creature.

IPC / DTO : ajouter Kind + ModelPath au PropDto (INTEGRATION.md à mettre à jour).

## Interaction des BgObject (non ciblables)

Le hook InteractWithObject ne marche que pour les GameObject (donc Creature). Pour les
BgObject, interaction maison, au choix :
- **nom cliquable** : rendre le label de NamePlateOverlay cliquable (rect sous la souris +
  clic gauche -> ouvrir le dialogue). Simple, fiable.
- ou **proximité + touche** : si le joueur est à < X m et appuie sur la touche d'interaction,
  le prop le plus proche parle.
Le nom overlay existe déjà pour les deux types (il lit prop.Position), donc il sert aussi
de point d'interaction pour les BgObject.

## UI (MainWindow)

- sélecteur de type (Creature / Objet).
- Creature -> champ ModelChara id (actuel).
- Objet -> champ chemin `.mdl` (coller), + plus tard un explorateur de fichiers facon Stagehand
  (nécessite une liste de chemins du jeu ; Stagehand en embarque une / AssetLibrary).

## Ordre de construction conseillé

1. BgObject spawn minimal : poser par chemin collé, voir l'objet apparaître (tester avec
   `bgcommon/hou/indoor/general/0401/bgparts/fun_b0_m0401.mdl`).
2. Cycle de vie (despawn/zone) + destruction propre.
3. Interaction nom cliquable pour BgObject.
4. UI type + champ chemin.
5. (plus tard) explorateur de fichiers, sync IPC du nouveau champ.
