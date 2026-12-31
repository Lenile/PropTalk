# PropTalk

Plugin **Dalamud** (FFXIV) pour poser des **objets RP interactifs** dans le monde et leur attacher un **dialogue** : clic droit sur l'objet → « Examiner » → une bulle s'affiche, comme quand on parle à un PNJ.

> Exemple : tu poses une plume sur une table. Un joueur fait clic droit → *« Sur cette feuille est écrit que la petite fille se languit de son époux… »*

**Autonome** : aucune dépendance à StageEnd, Brio ou un autre plugin.

Commande : `/proptalk` (ou `/pt`).

---

## État : v0.1 (prototype)

Première version, à compiler et tester. Ce qui est en place :

- Config + sauvegarde des objets posés (nom, modèle, position, rotation, échelle, pages de dialogue)
- Fenêtre de gestion : poser un objet à sa position, l'éditer, le supprimer
- Entrée « Examiner » au clic droit sur un objet posé (API ContextMenu de Dalamud)
- Bulle de dialogue en ImGui, ancrée sur l'objet (projection monde→écran), avec pages successives
- (Re)spawn automatique des objets au changement de zone / login

### À valider en premier

Le **spawn de l'objet visible** se fait via `ClientObjectManager` (la mécanique que Brio utilise), dans `Core/PropSpawner.cs`. C'est la partie la plus sensible aux versions de FFXIVClientStructs : si la compilation casse, c'est quasi sûrement là. Tout y est isolé pour itérer facilement.

### Pistes v0.2+

- Sélecteur de modèle (liste lisible au lieu d'un id brut), en lisant la feuille `ModelChara`
- Marqueur visuel au-dessus des objets examinables
- Interaction par proximité + touche (en plus du clic droit)
- Arbre de dialogue avec choix
- Synchronisation pour que les autres voient les objets (type Mare)

## Licence

MIT. Usage RP.
