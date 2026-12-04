# Barotrauma « deux mondes » : découpage en tâches

Complète `barotrauma-deux-mondes.md`. Ce document découpe le projet en tâches **indépendantes et vérifiables**, à confier à des sessions Sonnet. Je les orchestre et je valide chaque livraison.

---

## 1. Règles du découpage

1. **Une tâche = un périmètre de fichiers.** Deux tâches qui tournent en parallèle ne touchent jamais le même fichier. Si c'est inévitable, elles passent l'une après l'autre.
2. **`WorldContext` est une classe `partial`.** Chaque tâche ajoute **son propre fichier** (`WorldContext.Items.cs`, `WorldContext.Characters.cs`…). Plus de conflit sur le fichier central.
3. **Les vagues 1 à 3 ne changent aucun comportement.** Elles sont vérifiables sans jouer : compilation, tests, analyse automatique. Les tests en jeu ne commencent qu'à la vague 4.
4. **Les tâches de conception restent chez l'orchestrateur.** API du contexte, threads, protocole réseau : je les fais ou j'en écris la spécification. Les tâches confiées à Sonnet sont **mécaniques ou bien spécifiées**.
5. **Chaque tâche livre une branche et un rapport** : ce qui a été fait, chaque cas ambigu et la décision prise, les questions ouvertes. **En cas de doute, la session s'arrête et le signale** au lieu de deviner.
6. **Les fonctions pures démarrent tôt.** Calcul de coût, machine à états du plan, vérifications automatiques : elles ne dépendent pas du fork et peuvent avancer en parallèle dès le début.

## 2. Organisation du dépôt et validation

- **Dépôt :** fork de `FakeFishGames/Barotrauma` sur ton GitHub.
- **Branche d'intégration :** `two-worlds/main`. Je suis le seul à y fusionner.
- **Branche par tâche :** `two-worlds/T13-item-lists`, etc., créée depuis l'état courant de `two-worlds/main`.
- **Lancement :** une session par tâche (`create_session`, modèle Sonnet), sur la branche d'intégration, avec la **fiche de tâche** comme instruction.
- **Validation par l'orchestrateur**, dans cet ordre :
  1. **Contrôle du périmètre** (script) : `git diff --name-only` ne contient que les fichiers autorisés par la fiche.
  2. **Compilation** du serveur Linux, du client Linux et du DLC (Linux).
  3. **Tests** : les tests existants (`BarotraumaTest`), plus le test des variables globales (T02).
  4. **Relecture du diff** : pas de changement de comportement, pas de reformatage, pas de renommage hors fiche.
  5. **Vérifications propres à la tâche**, listées dans sa fiche.
  6. **Fusion** dans `two-worlds/main`, puis lancement des tâches qui en dépendaient.
- **Si la validation échoue :** retour à la même session avec la liste des problèmes (via `send_message`), ou correction directe si c'est mineur.
- **Points d'arrêt humains :** après les vagues 4, 5 et 6, tu fais une session de test en jeu avec une check-list que je fournis.

### Modèle de fiche de tâche

```
ID / Titre
Objectif         : une phrase
Contexte         : sections de barotrauma-deux-mondes.md à lire, décisions déjà prises
Dépend de        : IDs fusionnés avant de commencer
Fichiers permis  : liste ou motifs ; tout le reste est interdit
Interdits        : changer un comportement, reformater, renommer, toucher aux fichiers hors liste
Étapes           : liste précise
Critères         : compile (scripts/verify.sh), tests verts, + critères propres à la tâche
Livrable         : branche two-worlds/<ID>-<slug> + section dans docs/two-worlds/reports/<ID>.md
En cas de doute  : s'arrêter, écrire la question dans le rapport, pousser ce qui est fait
```

---

## 3. Les tâches

Tailles : **S** petite, **M** moyenne, **L** grande. **Orch.** = faite par l'orchestrateur. **Sonnet** = confiable à une session.

### Vague 0 : socle (en série, Orch. sauf T03)

| ID | Tâche | Qui | Taille | Livrable / critère |
|---|---|---|---|---|
| **T00** | Environnement : script d'installation du SDK .NET, `scripts/verify.sh` (compilation serveur, client et DLC Linux + tests + contrôle de périmètre), mesure de référence (temps de compilation, avertissements) | Orch. | S | Le jeu non modifié compile et les tests passent avec un seul script |
| **T01** | Squelette `WorldContext` : classe `partial`, `Current`, `Default`, `using (WorldContext.Enter(ctx))`, `Kind` (Game / Editor / Test). Pour l'instant, `Kind` est **déduit de l'écran actif**, ce qui garantit l'absence de changement. Plus `docs/two-worlds/conventions.md`. | Orch. | S | Compile, rien ne change |
| **T02** | Test « variables globales du monde » : il liste par réflexion les champs statiques des types concernés et échoue sur tout champ **non classé** dans `docs/two-worlds/static-inventory.csv` | Orch. | S | Le test passe sur le code actuel |
| **T03** | **Inventaire et classement** de toutes les variables statiques des dossiers Map, Items, Characters, Physics, Networking, GameSession, Screens et GameMain. Catégories : monde / cache temporaire / préfabriqué-contenu / interface globale / réglages. Une justification par ligne, et la tâche qui le prendra en charge. **Aucun code modifié.** | Sonnet | M | `static-inventory.csv` complet ; je vérifie un échantillon |

T03 peut tourner **en même temps** que T00 à T02. T02 consomme son résultat.

### Vague 1 : ranger l'état du monde dans le contexte (en parallèle, Sonnet)

Pour toutes ces tâches : **un seul contexte existe**, aucun point d'appel n'est modifié. Chaque champ statique devient une propriété qui renvoie `WorldContext.Current.X`, et les champs sont ajoutés dans le fichier `WorldContext.<Domaine>.cs` de la tâche. Critère commun : compile, tests verts, les champs traités passent de « monde, non traité » à « dans le contexte » dans l'inventaire.

| ID | Périmètre | Fichiers principaux | Taille |
|---|---|---|---|
| **T10** | Annuaire d'identifiants : `Entity.dictionary`, `FindFreeId`, `FindFreeIdBlock` | `Map/Entity.cs` | S |
| **T11** | Entités de carte : `MapEntity.MapEntityList`, `Structure.WallList`, `Hull.HullList`, `Hull.EntityGrids`, `Gap.GapList`, `WayPoint.WayPointList` | `Map/MapEntity.cs`, `Structure.cs`, `Hull.cs`, `Gap.cs`, `WayPoint.cs` (partagés) | M |
| **T12** | Objets : `Item.ItemList` et ses sous-listes (`_repairableItems`, `_containerItems`, `_sonarVisibleItems`…), `itemsWithPendingConditionUpdates` | `Items/Item.cs` (partagé) | M |
| **T13** | Listes des composants d'objets : `Ladder.List`, `Door.doorList`, `DockingPort.list`, `Sonar.SonarList`, `WifiComponent.list`, `ElectricalDischarger.list`, `Powered.poweredList`/`Grids`/`ChangedConnections`, `PowerTransfer.recipientsToRefresh`, `LightComponent.ActivePlantLightSources`, `Turret.projectiles` | `Items/Components/**` | M |
| **T14** | Personnages : `Character.CharacterList`, `Ragdoll.list`, `AITarget.List`, `BallastFloraBehavior._entityList`, `Character.Controlled` (client) | `Characters/**`, `Map/Creatures/BallastFloraBehavior.cs` | M |
| **T15** | Sous-marins et niveau : `Submarine.loaded`, `MainSub`, `MainSubs`, `visibleEntities`, `visibleSubs`, `checkSubmarineBorders`, `Level.Loaded` | `Map/Submarine.cs` (partagé et client), `Map/Levels/Level.cs` | M |
| **T16** | Physique et singletons de `GameMain` : `GameMain.World`, `LightManager`, `ParticleManager` (client et serveur), `PhysicsBody.list`/`activeBodyList` | `GameMain.cs` (client, serveur), `Physics/PhysicsBody.cs` | M |
| **T17** | Rendu côté client : `ConvexHull.HullLists`, `RoundSound` (`roundSounds`, `roundSoundByPath`), état interne de `LightManager` **sans toucher à `GameMain.cs`** | `Map/Lights/**`, `Map/RoundSound.cs` | M |

Remarque : `Submarine.MainSub` est utilisé 394 fois, mais T15 ne change que sa déclaration. Le volume de travail ne dépend pas du nombre d'utilisations.

### Vague 2 : faire vivre plusieurs contextes (en série ou avec peu de parallélisme)

| ID | Tâche | Qui | Taille | Critère |
|---|---|---|---|---|
| **T20** | Déchargement par contexte : `Submarine.Unload`, `Entity.RemoveAll` et assimilés ne vident que le contexte courant. `WorldContext.Dispose` libère tout, physique comprise. | Sonnet (spéc. Orch.) | M | Test unitaire : créer deux contextes, charger un sous-marin dans chacun, en décharger un, l'autre reste intact |
| **T21** | Threads : `Current` propre à chaque thread, avec repli sur `Default`. Le thread de lancer de rayons de `LightManager` est fixé sur son contexte. Revue des tâches de fond de `SubmarinePreview`. | Orch. | M | Revue + test : le thread lit le bon contexte |
| **T22** | Coroutines : `CoroutineHandle` mémorise son contexte de création et s'exécute dedans | Sonnet | S | Test unitaire avec deux contextes |
| **T23** | Audit des caches temporaires statiques (`Explosion.damages`, `tempOverlappingItems`, `Holdable`, `RepairTool`…) : confirmer qu'ils ne survivent pas à l'appel. Corriger ceux qui posent problème. | Sonnet | S | Rapport ligne par ligne + inventaire à jour |
| **T24** | Test de bout en bout **sans interface** : charger deux sous-marins dans deux contextes, avancer la simulation de l'un, vérifier que l'autre n'a pas bougé (identifiants, positions, eau) | Sonnet | M | Test vert dans `BarotraumaTest` |

### Vague 3 : remplacer les tests « quel écran ? » par « quel contexte ? » (en parallèle, Sonnet)

On compte 184 tests dans 57 fichiers. **Chaque test est d'abord classé** :
- (a) il parle de **l'interface affichée** : on le garde ;
- (b) il parle du **mode du monde** (édition ou jeu) : on le remplace par `WorldContext.Current.Kind`.

Le rapport de chaque tâche contient le tableau de classement. Comme `Kind` est encore déduit de l'écran (T01), **le comportement ne change pas**.

| ID | Groupe de fichiers | Tests |
|---|---|---|
| **T30** | Objets côté client : `Inventory.cs`, `Item.cs`, `CharacterInventory.cs`, `Connection.cs`, `Wire.cs`, `Turret.cs`, `ItemContainer.cs`, `ConnectionPanel.cs`, `CustomInterface.cs`, `ItemLabel.cs`, `PowerDistributor.cs` | ~45 |
| **T31** | Objets et carte côté partagé : `Item.cs`, `ItemComponent.cs`, `Holdable.cs`, `Pickable.cs`, `ItemContainer.cs`, `ConnectionPanel.cs`, `Wire.cs`, `Controller.cs`, `Terminal.cs`, `Hull.cs`, `Gap.cs`, `WayPoint.cs`, `Submarine.cs`, `LinkedSubmarine.cs`, `ItemAssemblyPrefab.cs` | ~33 |
| **T32** | Personnages, interface et son : `Character.cs` (partagé et client), `CharacterHUD.cs`, `GUI.cs`, `GUITextBox.cs`, `ChatBox.cs`, `SoundPlayer.cs`, `Camera.cs`, `CameraTransition.cs`, `HintManager.cs`, `EventManager.cs`, `LightSource.cs`, et côté client `MapEntity.cs`, `Hull.cs`, `Gap.cs`, `Structure.cs`, `WayPoint.cs`, `SerializableEntityEditor.cs` | ~50 |
| **T33** | Consoles de debug : `DebugConsole.cs` (client, serveur, partagé) | 25 |
| **T34** | Réseau et campagne : `GameClient.cs`, `ChatMessage.cs`, `P2PClientPeer.cs`, `MultiPlayerCampaign.cs` (client), `MultiPlayerCampaignSetupUI.cs`, `VoipServer.cs`, `GameSession.cs`, `AchievementManager.cs`. **C'est le groupe le plus sensible :** ici, « écran de jeu » veut souvent dire « je suis dans la manche ». Classement par Sonnet, décisions validées par l'orchestrateur. | ~20 |

Les 5 tests de `SubEditorScreen.cs` et les 2 de `GameMain.cs` restent à l'orchestrateur (vague 4).

### Vague 4 : deux contextes en solo (premier point d'arrêt humain)

| ID | Tâche | Qui | Taille |
|---|---|---|---|
| **T40** | Boucle principale : mettre à jour le contexte du jeu, puis celui de l'éditeur. N'afficher que l'écran actif. `Kind` devient une **vraie propriété du contexte** et n'est plus déduit de l'écran. Commande de debug `shipyard` pour ouvrir l'éditeur pendant une partie solo. | Orch. | L |
| **T41** | Entrées et caméra : le personnage ne reçoit plus d'entrées pendant l'édition, chaque contexte a sa caméra, retour au jeu propre | Sonnet | M |
| **T42** | Mode test de l'éditeur dans un **troisième contexte** temporaire, sans toucher à `GameMain.GameSession` (`SubEditorScreen.TestSubmarine`) | Sonnet | M |
| **T43** | Check-list de test en jeu solo + journal de diagnostic (contexte actif, nombre d'entités par contexte) | Sonnet | S |

**Point d'arrêt :** tu joues en solo, tu ouvres l'éditeur en pleine partie, tu édites, tu testes, tu reviens. La partie a continué normalement.

### Vague 5 : multijoueur avec un seul éditeur (deuxième point d'arrêt humain)

| ID | Tâche | Qui | Taille |
|---|---|---|---|
| **T50** | Client réseau : lecture des messages et envoi des mises à jour **toujours dans le contexte du jeu**. « Envoyer les mises à jour de jeu » dépend de « je suis dans la manche », plus de l'écran. | Orch. | M |
| **T51** | Le serveur stocke le plan dans la sauvegarde de campagne et le transfère : envoi du XML au client qui édite, réception des sauvegardes, contrôle des permissions | Sonnet (spéc. Orch.) | M |
| **T52** | Terminal « chantier naval » : une interaction en jeu qui ouvre l'éditeur sur le plan. Permission ManageCampaign pour valider. | Sonnet | M |

**Point d'arrêt :** à deux ou trois joueurs, l'un édite, les autres jouent, et personne ne se désynchronise.

### Vague 6 : édition à plusieurs (troisième point d'arrêt humain)

**Décision d'architecture (Orch.) :** dans un premier temps, le serveur **numérote et relaie** les commandes sans les appliquer lui-même. Chaque client les applique dans l'ordre reçu, ce qui donne des identifiants identiques partout. Un client désigné envoie un instantané du plan à chaque sauvegarde. Le serveur fera foi plus tard seulement, si c'est nécessaire.

| ID | Tâche | Qui | Taille |
|---|---|---|---|
| **T60** | Découper `SubEditorCommands.cs` en **un fichier par commande**. Purement mécanique : ça permet de paralléliser T61. | Sonnet | S |
| **T61a** | Sérialisation de `TransformCommand` et `TransformToolCommand` (références → identifiants) | Sonnet | M |
| **T61b** | Sérialisation de `PropertyCommand` | Sonnet | M |
| **T61c** | Sérialisation de `AddOrDeleteCommand`, `InventoryPlaceCommand` et `InventoryMoveCommand` (via XML, circuits compris) | Sonnet | L |
| **T62** | Protocole : numérotation par le serveur, file d'application côté client, **empreinte de l'état** toutes les N commandes pour détecter une désynchronisation et renvoyer un instantané complet | Orch. | L |
| **T63** | Inventaire des actions d'édition qui **ne passent pas** par `StoreCommand` (câblage, dessin de coque…) et conversion en commandes | Sonnet | M |
| **T64** | Annulation (Ctrl+Z) par joueur : une annulation devient une commande inverse diffusée | Sonnet | M |
| **T65** | Présence : curseurs et sélections des autres joueurs, verrou sur l'objet en cours de modification | Sonnet | M |

### Vague 7 : intégration chantier

| ID | Tâche | Qui | Taille | Peut démarrer |
|---|---|---|---|---|
| **T70** | **Calcul du coût** de la différence entre deux XML de sous-marin (objets ajoutés ou retirés, surface de murs et de coque). Fonction pure + tests. Remboursement intégral de ce qui a été payé au chantier. | Sonnet | M | **Dès la vague 0** |
| **T71** | **Machine à états du plan** (brouillon → validé → en construction → appliqué, plus annulation), enregistrement dans la sauvegarde, reçus pour le remboursement intégral. Fonction pure + tests. | Sonnet | M | **Dès la vague 0** |
| **T72** | **Vérifications automatiques** sur le XML : flottabilité et ballasts, bilan électrique, câbles non branchés, portes et sas, trous de coque, alignement du sas d'amarrage. Fonctions pures + tests. | Sonnet | L | **Dès la vague 0** |
| **T73** | Application du plan : remplacement dans `OwnedSubmarines`, transfert des objets, conservation de l'ancienne version et retour en arrière avec remboursement à 100 % | Sonnet (spéc. Orch.) | M | Après la vague 5 |
| **T74** | Interface : panneau de coût dans l'éditeur, file d'attente, catalogue limité aux objets débloqués par la recherche du DLC | Sonnet | L | Après les vagues 4 et 7 (T70, T71) |

---

## 4. Parallélisme possible

```
Vague 0 : T00 → T01 → T02            (Orch., en série)
          T03                        (Sonnet, en parallèle)
          T70, T71, T72              (Sonnet, en parallèle, indépendants du fork)
Vague 1 : T10…T17                    (jusqu'à 8 sessions en parallèle)
Vague 2 : T20, T22, T23 en parallèle ; T21 (Orch.) ; T24 après T20
Vague 3 : T30…T34                    (5 sessions en parallèle)
Vague 4 : T40 (Orch.) → T41, T42, T43 en parallèle      → test humain
Vague 5 : T50 (Orch.) → T51, T52 en parallèle            → test humain
Vague 6 : T60 → T61a/b/c en parallèle ; T62 (Orch.) ; T63, T64, T65 → test humain
Vague 7 : T73, T74
```

Au plus fort, on a **8 sessions en parallèle** (vague 1). Il y a **6 tâches d'orchestrateur** : T00 à T02, T21, T40, T50 et T62, plus les spécifications de T20, T51 et T73.

## 5. Ce qu'il faut avant de lancer

1. **Un fork sur ton GitHub**, accessible en écriture depuis les sessions.
2. **Un environnement cloud** avec le SDK .NET et accès à NuGet pour compiler. Je le prépare à T00, avec un script d'installation que tu valideras.
3. **Ton accord pour lancer des sessions Sonnet en parallèle.** Chaque session a un coût, et la vague 1 en mobilise jusqu'à 8.

## 6. Limites de l'orchestration

- Une session qui termine sans erreur **ne me prévient pas toujours**. Je vérifie leur état régulièrement (`get_session`, `list_events`).
- Je compile et je teste, mais **je ne peux pas jouer**. Les points d'arrêt humains des vagues 4 à 6 sont indispensables.
- Une validation automatique verte ne garantit pas l'absence de bug subtil. C'est pour ça que les vagues 1 à 3 sont **strictement sans changement de comportement** : un écart y est un bug, facile à repérer à la relecture.
