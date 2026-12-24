# Mike

**Quelles tâches Windows méritent votre attention ce matin ?** Mike regroupe les tâches planifiées du poste et permet de consulter leur état, leur dernier code de retour et leur prochaine exécution. Cette première version est en lecture seule.

[**Télécharger la première version**](https://github.com/jwb-groupe/MIKE/releases/tag/v0.1.0) · [Avancement](CHANGELOG.md)

![Démonstration avec six tâches fictives et le détail du contrôle des commandes](apercu.png)

## Essayer en deux minutes

- **Démo sans installation** — Téléchargez [index.html](https://github.com/jwb-groupe/MIKE/releases/download/v0.1.0/index.html) et ouvrez-le dans un navigateur. Les six tâches sont fictives. Dans **Parcours V3**, suivez une commande dont le traitement renvoie un code zéro alors qu’il manque une ligne. Aucune connexion à une IA ou à vos tâches Windows.
- **Mon poste** — Sous Windows x64, installez le [runtime ASP.NET Core 10 x64](https://dotnet.microsoft.com/download/dotnet/10.0) si nécessaire. Décompressez l’archive Windows de la version et lancez `Mike.exe` avec vos droits habituels. Le binaire de préversion est non signé. Vous pouvez aussi compiler les sources ci-dessous.

Le navigateur ouvre [la console locale](http://127.0.0.1:51247). Sélectionnez **À vérifier**, puis une tâche. Un code non nul demande une vérification dans son contexte. Un code zéro ne garantit pas la conformité du résultat métier.

## Compiler depuis les sources

Prérequis pour la supervision réelle — Windows, Planificateur de tâches et SDK .NET 10. Aucune dépendance NuGet supplémentaire.

```powershell
dotnet build -c Release
dotnet run -c Release --no-build -- --test
dotnet run -c Release --no-build
```

La commande de test contrôle dix cas de classement et de dates. Pour démarrer sans ouvrir de navigateur, ajoutez `-- --no-browser` à la dernière commande. Arrêtez le processus avec Ctrl+C dans sa console. Fermer l’onglet laisse le processus actif.

## Données et limites

- Le service écoute sur la boucle locale IPv4, port 51247. Il lit le Planificateur via COM et présente uniquement les noms, dossiers, états, dates et codes. Il ne lance, ne modifie et ne désactive aucune tâche.
- Seules les tâches visibles avec les droits de l’utilisateur sont comptées, hors tâches masquées et arborescence `\Microsoft\Windows`. Un dossier inaccessible peut contenir plusieurs tâches. Le tableau signale les lectures partielles détectées.
- La vue active interroge le poste toutes les 60 secondes. Les résultats restent en mémoire, avec un cache de cinq secondes. Les noms de tâches peuvent être sensibles. Utilisez la démo pour une présentation.
- Application locale destinée à un poste de confiance. Les autres processus locaux peuvent interroger le service. Ne l’exposez pas sur le réseau.
- Les scripts lancés hors du Planificateur, la collecte distante, le pilotage des IA et les commandes d’intervention ne sont pas inclus dans cette version.

## Suite envisagée

Comparer le code de sortie au résultat attendu, puis réunir plusieurs postes et suivre les missions entre agents. La vue **Parcours V3** illustre ce dernier objectif avec un exemple fictif.

Pour signaler un problème, décrivez le comportement avec des données anonymisées. Ne joignez aucun journal privé ni identifiant de connexion.
