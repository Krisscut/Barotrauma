# Barotrauma : deux mondes simultanés pour l'édition en multi

Analyse de faisabilité, 4 décembre 2026.
Code analysé : `FakeFishGames/Barotrauma`, commit `f2e2ea8` (2 déc. 2026, avec le DLC Home & Harbor).

## Objectif

Pendant une manche de campagne multijoueur, un ou plusieurs joueurs ouvrent l'éditeur de sous-marin du jeu sur un **plan** du sous-marin et l'éditent ensemble. Pendant ce temps, la manche continue pour tout le monde, y compris pour eux : leur personnage reste dans le monde et le réseau reste synchronisé. Les modifications sont appliquées plus tard, par le système de plan, de file d'attente et de construction déjà décrit.

## 1. Le problème : le jeu suppose un seul monde

L'éditeur et le jeu partagent le même état global (des champs `static`) :

| État global | Références | Fichiers |
|---|---|---|
| `GameMain.GameSession` | 1085 | 207 |
| `Character.Controlled` | 764 | 131 |
| `Level.Loaded` | 574 | 121 |
| `Submarine.MainSub` | 394 | 98 |
| `Character.CharacterList` | 200 | 93 |
| `Item.ItemList` | 150 | 75 |
| `GameMain.LightManager` | 114 | 23 |
| `GameMain.World` (physique Farseer) | 91 | 23 |
| `Entity.FindEntityByID` (annuaire d'identifiants) | 79 | 52 |
| `Submarine.Loaded` | 77 | 47 |
| `MapEntity.MapEntityList` | 64 | 18 |
| `Hull.HullList` | 58 | 35 |
| `WayPoint.WayPointList` | 56 | 29 |

On compte aussi environ **60 autres collections statiques liées au monde**, dont `Gap.GapList`, `Structure.WallList`, `Powered.Grids`, `PhysicsBody.List`, `Ragdoll.list`, `AITarget.List`, `Sonar.SonarList`, `Door.doorList`, `DockingPort.list`, `Ladder.List`, `WifiComponent.list`, `ConvexHull.HullLists`, `RoundSound`, les sous-listes de `Item` (`_repairableItems`, `_containerItems`, etc.) et `Hull.EntityGrids`.

L'inventaire brut des collections statiques des dossiers Map, Items, Characters, Physics, Networking et GameSession compte 129 lignes. Certaines sont du cache ou des préfabriqués (prefabs), sans lien avec le monde.

Il y a aussi **184 tests sur l'écran actif, dans 57 fichiers**, par exemple `Screen.Selected == GameMain.SubEditorScreen`, `IsSubEditor()` ou `Screen.Selected == GameMain.GameScreen`. Le code des objets et le client réseau changent de comportement selon l'écran affiché.

## 2. L'approche retenue : un « contexte de monde » interchangeable

Réécrire plus de 1 000 points d'appel pour passer le monde en paramètre n'est pas réaliste. On fait plutôt ceci :

1. Créer une classe `WorldContext` qui **regroupe tout l'état lié au monde** : annuaire d'identifiants, listes d'entités, monde physique, `MainSub`, `Level`, `Controlled`, gestionnaire de lumières, grilles électriques, etc.
2. **Transformer chaque champ statique en propriété** qui renvoie l'élément correspondant du contexte courant :
   ```csharp
   // avant
   public static readonly List<Item> ItemList = new List<Item>();
   // après
   public static List<Item> ItemList => WorldContext.Current.Items;
   ```
   En C#, l'appel `Item.ItemList` s'écrit de la même façon pour un champ et pour une propriété. **Les 1 000+ points d'appel restent inchangés.** J'ai vérifié qu'aucun n'utilise ces listes en `ref` ou `out`, et aucun ne leur assigne une nouvelle valeur. Ces deux cas auraient bloqué la conversion.
3. La boucle principale **change de contexte** autour de chaque traitement :
   ```text
   Frame :
     WorldContext.Current = gameWorld   → GameScreen.Update(), Client.Update() (réseau)
     WorldContext.Current = editorWorld → SubEditorScreen.Update(), synchro des commandes d'édition
     Dessin : le contexte de l'écran affiché (l'éditeur pour le joueur qui édite)
   ```
4. Les tests sur l'écran actif deviennent des **tests sur le contexte** : `IsSubEditor()` vérifie `WorldContext.Current.IsEditor`, et le client réseau vérifie « je suis dans la manche » au lieu de « l'écran de jeu est affiché ».

Ce que ça apporte directement :
- **Plus de conflit d'identifiants.** Chaque monde a son propre annuaire.
- **Plus de collisions physiques ni d'interférence avec l'IA, l'eau ou les lumières.** Chaque monde a sa propre physique et ses propres listes, donc les bots ne voient jamais les objets du plan.
- **L'éditeur reste celui du jeu.** Il fonctionne dans son contexte comme en solo.

### Ce qui reste partagé ou à trancher

| Élément | Décision proposée |
|---|---|
| `GameMain.GameSession` (1085 réf.) | **Partagé** : c'est la campagne. Beaucoup de code d'entité se comporte autrement quand la session est vide, et l'éditeur tourne aujourd'hui sans session. À vérifier : dans le contexte éditeur, faire renvoyer `null`, ou ajouter un test explicite. |
| Préfabriqués, contenu, réglages | Partagés, ils ne dépendent pas du monde. |
| GUI, entrées, caméra | Partagés, mais seul l'écran affiché reçoit les entrées. Le personnage du joueur qui édite ne reçoit plus d'entrées dans le monde du jeu. |
| `Character.Controlled` | Propre à chaque contexte : vaut `null` dans le monde de l'éditeur. |
| Sons de manche, particules | Propres à chaque contexte, ou coupés dans l'éditeur. |
| Caches temporaires statiques (`Explosion.damages`, `tempOverlappingItems`, etc.) | Peuvent rester partagés, puisqu'ils ne sont utilisés que pendant un appel. À vérifier au cas par cas. |

## 3. Points durs identifiés

1. **Les threads en arrière-plan.**
   - `LightManager` lance un thread de lancer de rayons (`rayCastThread`, `LightManager.cs:96`). Ce thread lit les listes globales. Si le contexte courant change sur le thread principal, il lirait le mauvais monde. Il faut lui donner une référence à son propre contexte, ou rendre `Current` propre à chaque thread (`[ThreadStatic]` / `AsyncLocal`), le thread se fixant sur son contexte à la création.
   - La physique peut tourner dans un thread séparé (`RUN_PHYSICS_IN_SEPARATE_THREAD`, `GameScreen.cs:79`). C'est une option de compilation, désactivée a priori : on la laisse désactivée.
   - Génération des aperçus (`SubmarinePreview`) en tâche de fond : à vérifier.
2. **Les références qui passent d'un monde à l'autre.** Les objets qui gardent une liste statique en mémoire, et les rappels (événements, coroutines) déclenchés dans un contexte mais exécutés dans l'autre. Les **coroutines** (`CoroutineManager`) devront mémoriser leur contexte de création.
3. **Le réseau.** Les messages du serveur concernent le monde du jeu. `Client.Update()` et la lecture des messages doivent toujours tourner dans le contexte du jeu. Il faut aussi corriger les tests d'écran de `GameClient.cs` (l. 568 `SendIngameUpdate`, l. 2053, etc.).
4. **Le côté serveur.** Si on veut que le serveur fasse foi, il lui faut lui aussi un contexte « plan » et le moyen d'appliquer les commandes. Or les commandes d'édition (`SubEditorCommands.cs`) n'existent que dans le code client, mélangées à de l'interface. Il faudrait les déplacer dans le code partagé.
5. **Le mode test de l'éditeur.** Il crée une `GameSession`, puis la remet à `null` (`SubEditorScreen.cs:1232-1257`). Il faut le faire tourner dans un **troisième contexte**, local, sans toucher à la session de campagne.
6. **`Submarine.Unload()`.** Elle vide les listes globales. Avec les contextes, elle ne doit vider que le contexte courant. C'est une bonne nouvelle, puisque c'est exactement ce qu'on veut.

## 4. Édition à plusieurs dans ce modèle

- **Chaque action passe déjà par `SubEditorScreen.StoreCommand(Command)`** (l. 5827, 25 appels côté client). On l'intercepte et on envoie une **version sérialisée** de la commande.
- **Les identifiants sont attribués de façon déterministe.** Le code prend toujours le premier identifiant libre (`Entity.FindFreeId`). Si tous les clients appliquent **les mêmes commandes dans le même ordre**, imposé par le serveur, ils obtiennent les mêmes identifiants. Le serveur numérote donc les commandes, et chaque client les applique dans cet ordre (réplication « en pas synchronisés »).
- **Sérialiser les commandes.** Elles gardent aujourd'hui des références directes aux entités. Il faut les traduire en identifiants. Pour les ajouts et suppressions, on peut envoyer le XML des entités : `AddOrDeleteCommand` clone et sérialise déjà en XML, circuits compris.
- **Annuler (Ctrl+Z) à plusieurs.** Une annulation devient une nouvelle commande inverse, diffusée comme les autres, et chaque joueur n'annule que ses propres actions.
- **Actions qui ne passent pas par `StoreCommand`** (certains gestes de câblage ou de dessin de coque) : à inventorier.

## 5. Contraintes non techniques

- **Licence (`EULA.txt`).** Modifier le jeu est autorisé, sans usage commercial et en tant que mod. On ne peut le distribuer qu'à des personnes qui possèdent déjà le jeu, avec une mention claire de modification. **Interdit de contourner Steam ou les protections** : la vérification de possession du DLC doit être conservée.
- **C'est un fork, pas un plugin.** Harmony ne sait pas transformer un champ statique en propriété. On pourrait réécrire le bytecode de toutes les méthodes concernées, mais ce serait très fragile. Conséquence : chaque joueur et le serveur doivent installer la version modifiée, sans téléchargement automatique par le Workshop.
- **Mises à jour du jeu.** La conversion touche surtout les **déclarations**, environ 80 champs dans quelques dizaines de fichiers, plus la boucle principale, le client réseau et les tests d'écran. Les points d'appel ne changent pas, ce qui réduit les conflits à chaque mise à jour. Mais tout nouveau champ statique ajouté par les développeurs devra être repéré et rangé dans le contexte. Un **test automatique** qui liste les champs statiques des types du monde et échoue s'il en apparaît un nouveau rend ça gérable.
- **Remonter le changement aux développeurs.** Le dépôt accepte les contributions (`CONTRIBUTING.md`). L'isolation du monde de l'éditeur a un intérêt en soi : le mode test de l'éditeur en profiterait aussi. Si elle était intégrée au jeu officiel, la maintenance disparaîtrait.

## 6. Plan de travail proposé

> Le découpage détaillé en tâches à confier à des sessions est dans **`barotrauma-deux-mondes-taches.md`**. Le tableau ci-dessous en est le résumé.

| Étape | Contenu | Critère de réussite |
|---|---|---|
| **0. Environnement** | Fork, branche, installation du SDK .NET, compilation du serveur Linux et du client Linux | Le jeu non modifié compile |
| **1. Annuaire d'identifiants et listes principales** | `WorldContext` contenant `Entity.dictionary`, `MapEntityList`, `ItemList`, `HullList`, `GapList`, `WallList`, `WayPointList`, `Submarine.loaded` et `MainSub`. Un seul contexte, aucun changement de comportement. | Compile, le jeu fonctionne comme avant |
| **2. Le reste de l'état du monde** | Physique (`GameMain.World`), `Level.Loaded`, `Controlled`, lumières, grilles électriques, autres collections. Test automatique de détection des champs statiques. | Compile, le test passe |
| **3. Deux contextes en solo** | Ouvrir l'éditeur dans un second contexte pendant une partie solo. La boucle met à jour les deux. | La partie continue en arrière-plan pendant l'édition |
| **4. Multijoueur, un seul éditeur** | Correction des tests d'écran du client réseau, et des messages réseau traités dans le contexte du jeu | Un client édite pendant que les autres jouent, sans désynchronisation |
| **5. Édition à plusieurs** | Sérialisation des commandes, ordre imposé par le serveur, Ctrl+Z par joueur | Deux clients éditent le même plan |
| **6. Intégration chantier** | Plan, coûts, file d'attente, remboursement intégral, mode test dans un troisième contexte | Boucle complète en campagne |

Les étapes 1 et 2 sont des **refactorisations sans changement de comportement**. On peut les vérifier à la compilation et avec les tests existants (`BarotraumaTest`). Les étapes 3 et suivantes demandent des tests en jeu par des humains.
