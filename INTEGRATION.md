# PropTalk — Intégration sync / persistance partagée (IPC)

Ce document s'adresse au développeur d'un plugin de synchronisation (p.ex. **UmbraSync**)
qui veut faire persister et partager les objets PropTalk entre joueurs.

## Répartition des rôles

- **PropTalk** possède, affiche et rend interactifs les objets (spawn d'un acteur natif
  ciblable + menu « Lire la note » + bulle de dialogue). Il gère aussi bien les objets
  **locaux** (ceux du joueur, persistés dans sa config) que les objets **distants**
  reçus par IPC.
- **Le plugin de sync** (Umbra) transporte et persiste les données : il récupère les
  objets du joueur, les envoie au serveur, et pousse vers chaque client les objets des
  autres — y compris quand le propriétaire est hors ligne (c'est ça, la « persistance
  partagée »). Il n'a **pas** à spawner quoi que ce soit : il appelle PropTalk pour ça.

Autrement dit : Umbra fait pour PropTalk ce qu'il fait déjà pour Stagehand (décor), mais
le rendu + l'interaction restent chez PropTalk.

## Prérequis

Les deux joueurs doivent avoir **PropTalk installé** pour voir l'objet et lire la note.
Un client sans PropTalk ne verra rien (objet purement côté client).

## Contrat IPC

Toutes les portes sont préfixées `PropTalk.`. Version majeure actuelle : **1**.

| Porte | Signature | Sens | Rôle |
|---|---|---|---|
| `PropTalk.ApiVersion` | `Func<int>` | Umbra lit | Version majeure du contrat (1). 0/absent = PropTalk pas prêt. |
| `PropTalk.GetLocalProps` | `Func<string>` | Umbra lit | JSON des objets du joueur local (voir schéma). À uploader. |
| `PropTalk.LocalPropsChanged` | event (`SendMessage()`) | Umbra s'abonne | Émis quand les objets locaux changent → re-lire `GetLocalProps` et re-sync. |
| `PropTalk.ApplyRemoteProps` | `Action<string ownerId, string json>` | Umbra appelle | Donne à PropTalk le jeu d'objets **distants** d'un propriétaire. Remplace le précédent de ce `ownerId`. PropTalk les pose et les rend lisibles. |
| `PropTalk.ClearRemoteProps` | `Action<string ownerId>` | Umbra appelle | Retire les objets distants de ce propriétaire (déconnexion, hors zone, hors portée…). |
| `PropTalk.ClearAllRemoteProps` | `Action` | Umbra appelle | Retire tous les objets distants (changement de serveur, reset…). |

`ownerId` est une chaîne opaque côté PropTalk (utilise ton UID de pair). PropTalk s'en
sert juste comme clé de regroupement.

### Schéma JSON (tableau d'objets)

```json
[
  {
    "Id": "guid-stable",
    "Name": "Roche suspecte",
    "ModelCharaId": 465,
    "Territory": 982,
    "PosX": -64.3, "PosY": 10.0, "PosZ": 33.3,
    "Rotation": 0.0,
    "Scale": 1.0,
    "Pages": ["Sur cette pierre est gravé...", "...un second paragraphe."]
  }
]
```

- `Id` : identifiant **stable** de l'objet (garde-le tel quel d'un bout à l'autre pour que
  les mises à jour remplacent le bon objet, pas en créer un doublon).
- `Territory` : TerritoryType FFXIV ; `0` = partout. PropTalk ne pose un objet que dans la
  bonne zone, mais tu peux filtrer en amont pour n'envoyer que la zone courante.
- `Pages` : le texte de la note (ce que les autres liront). C'est ce qui doit voyager en
  plus de la position/modèle.

## Flux type

1. Le joueur A pose un objet → `LocalPropsChanged` est émis.
2. Umbra(A) lit `GetLocalProps`, envoie au serveur.
3. Le serveur garde la donnée (persistance, même A déconnecté) et la pousse aux clients
   présents dans la zone.
4. Umbra(B) reçoit la donnée et appelle `ApplyRemoteProps("A", json)`.
5. PropTalk(B) pose l'objet, ciblable, avec « Lire la note » → la note de A s'affiche.
6. A se déconnecte : si le serveur veut garder l'objet visible, il continue de le pousser ;
   sinon Umbra(B) appelle `ClearRemoteProps("A")`.

## Notes d'implémentation

- Les objets distants ne sont **jamais** écrits dans la config locale de PropTalk.
- Spawn PropTalk = acteur natif (`CreateBattleCharacter` + `CharacterSetup.SetupBNpc(0)` +
  `ObjectKind.Pc`, flag ciblable activé), rendu différé via `IsReadyToDraw`/`EnableDraw`.
- Appelle les portes depuis le thread framework du jeu.

## Contact

Repo : https://github.com/Lenile/PropTalk — ouvre une issue pour toute question ou ajustement
du contrat (il est jeune, on peut l'adapter à tes besoins).
