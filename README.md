# Mike

**Quelles tâches Windows méritent votre attention ce matin ?** Mike regroupe les tâches planifiées du poste et permet de consulter leur état, leur dernier code de retour et leur prochaine exécution. La console est en lecture seule.

[**Télécharger la préversion**](https://github.com/jwb-groupe/MIKE/releases/tag/v0.7.0) · [Avancement](CHANGELOG.md)

![Démonstration avec six tâches fictives et le détail du contrôle des commandes](apercu.png)

## Essayer en deux minutes

- **Démo sans installation** — Téléchargez [index.html](https://github.com/jwb-groupe/MIKE/releases/download/v0.7.0/index.html) et ouvrez-le dans un navigateur. Les six tâches sont fictives. Dans **Parcours V3**, suivez une commande dont le traitement renvoie un code zéro alors qu’il manque une ligne. Aucune connexion à une IA ou à vos tâches Windows.
- **Mon poste** — Sous Windows x64, installez le [runtime ASP.NET Core 10 x64](https://dotnet.microsoft.com/download/dotnet/10.0) si nécessaire. Décompressez l’archive Windows de la version et lancez `Mike.exe` avec vos droits habituels. Le binaire de préversion est non signé. Vous pouvez aussi compiler les sources ci-dessous.

Le navigateur ouvre [la console locale](http://127.0.0.1:51247). Sélectionnez **À vérifier**, puis une tâche. Un code non nul demande une vérification dans son contexte. Un code zéro ne garantit pas la conformité du résultat métier.

## Lire le journal

**Alertes 24 h** compte les tâches concernées. **À vérifier** porte sur le dernier résultat. Une même tâche peut être présente dans ces deux filtres. Les alertes signalent un démarrage impossible, une interruption, une erreur d’action ou une action terminée sans code nul confirmé. Plusieurs événements peuvent correspondre à la même exécution.

Sélectionnez un type d’alerte pour filtrer le journal par événement et par code. Un départ ignoré parce qu’une instance est active (322) se distingue d’un refus de démarrage (101). Le dépassement de délai (329) est compté une seule fois avec la fin d’action (201, code `0x8007050B`) si Windows indique le même identifiant d’instance pour la même tâche. Le journal complet conserve les deux lignes. En l’absence de correspondance, Mike ne déduit aucune cause à partir de la seule proximité des horaires.

Le journal opérationnel du Planificateur fournit les événements encore conservés des dernières 24 heures, dans la limite des 15 000 plus récents avant filtrage. La fiche montre les 100 derniers événements de la sélection. Mike signale un journal inaccessible, désactivé ou tronqué par son plafond. Il ne modifie aucun réglage et ne reconstitue pas les événements manquants.

## Observer les outils IA du poste

Ouvrez **IA locales** pour comparer Claude Code, Codex, Claude et ChatGPT. La vue compare deux relevés de la session Windows espacés d’environ une seconde. Elle s’actualise toutes les dix secondes lorsqu’elle est visible et garde les douze dernières mesures en mémoire dans cet onglet. Le service peut réutiliser un relevé de moins de quatre secondes.

- **Processus visibles** indique combien de processus reconnus sont présents au second relevé. Plusieurs processus peuvent dépendre d’une même application.
- **Comparables** désigne ceux qui ont gardé le même identifiant et la même heure de démarrage. Le temps processeur est cumulé sur ces processus, tous cœurs confondus. Zéro signifie qu’aucun temps supplémentaire n’a été mesuré. « Non mesuré » signale l’absence de processus comparable.
- La détection repose sur le nom des exécutables et, pour distinguer les deux outils Claude, sur leur emplacement. Des installations différentes peuvent manquer ou être mal classées. Un processus présent peut être en attente et un calcul distant peut continuer sans activité locale.
- Les cartes ne renseignent ni la mission en cours ni le quota. La vue **Projets & IA** donne les affectations déclarées. Mike ne lit aucune conversation, aucun argument de commande et aucun jeton. L’API renvoie uniquement les agrégats, le nom de l’outil et les informations de mesure. Ces données restent hors des exports MariaDB.

## Relier les projets

Dans le dossier local de l’utilisateur, créez un fichier de configuration texte UTF-8 et passez son chemin après l’option **--sources**. Par défaut Mike cherche **%LOCALAPPDATA%\Mike\sources.txt**. Ne publiez jamais ce fichier.

```text
C:\Exemple\registre.md
DEMO=C:\Exemple\missions
DEMO=C:\Exemple\autres-fiches
```

Le registre utilise un titre par projet (`## DEMO`), puis une ligne par couloir (`- **020_CL_TEST**` ou un tableau dont la première cellule contient ce code entre accents graves). Les suffixes CL et BN désignent Claude et Bernardo. Seuls les dossiers déclarés sont lus, sans descendre dans leurs sous-dossiers. Une fiche Markdown commence par un en-tête simple, par exemple

```yaml
---
type: mission
mission: EX_42_IMPORT
statut: en_cours
conversation: 020_CL_TEST
bloque_par: ""
---
```

La vue affiche les codes et les états ouverts (en_cours, a_faire, a_recetter, a_planifier). Le bouton Actualiser relit les sources après 15 secondes de cache. Les affectations décrivent des fiches et ne prouvent pas qu’une IA travaille. Les noms de projet et les codes restent visibles par les processus du poste.

## Suivre une mission jusqu’au contrôle

Dans **Missions**, recherchez une référence de mission, un lot ou une version. Les filtres par projet et par intervenant conservent le parcours complet des missions retenues. **Synthèses sourcées** limite la liste aux missions dont au moins une synthèse correspond encore au fichier vérifié. Cliquez sur **Actualiser** pour relire les sources (cache de 15 secondes). Le raccourci local est `http://127.0.0.1:51247/#missions`.

Une trace doit désigner un projet et une mission unique. Un identifiant court ambigu ou une référence absente reste sans attribution. Une fiche clôturée peut conserver son parcours sans réapparaître dans les missions ouvertes. Le couloir de la fiche, le responsable d’un lot et les intervenants d’une recette peuvent être différents. Aucune activité processeur ne sert à déduire une attribution.

### Trois niveaux de lecture

- **Document** — Dans les dossiers configurés, Mike lit les en-têtes Markdown des types `rapport`, `controle`, `note_recette`, `recette`, `livrable`, `livraison` ou `note_analyse`. Il faut un champ `mission`, un `couloir` ou une `conversation` au format `020_CL_TEST`, et une `date` ISO. Le nom de fichier et le type indiquent l’existence d’une pièce. Aucun verdict déduit.
- **Lot** — Le fichier facultatif `suivi.local.json`, voisin de la configuration de sources, peut désigner un CSV par projet dans `Registers`. Séparateur point-virgule, avec les colonnes `lot`, `responsable`, `etat`, `missions_liees` (codes séparés par des virgules), `mis_a_jour` (AAAA-MM-JJ). Les colonnes décalées sont rejetées. Sur le format courant à dix colonnes, Mike tolère les séparateurs excédentaires du dernier commentaire `par` lorsque les positions attendues sont conservées et que la date est valide.
- **Synthèse** — Dans `Events`, l’opérateur ou un outil local fournit la date, le couloir, une étape, une synthèse et l’empreinte SHA-256 du rapport Markdown relu. Mike vérifie les octets du fichier et masque la synthèse si la pièce change ou devient inaccessible. Une empreinte conforme ne garantit ni l’auteur ni le contenu du document. La validation d’un correctif ne clôture pas automatiquement la mission.

### Exemple à essayer en local

Après avoir raccordé la mission `EX_42` du projet `DEMO`, créez un rapport Markdown d’essai, puis adaptez les valeurs ci-dessous. Le fichier est privé. Utilisez des chemins locaux absolus et une synthèse sans secret. Seuls le nom de fichier et les champs d’affichage sont transmis à la vue locale. Les rapports restent hors de l’export MariaDB.

```json
{
  "Registers": {},
  "Events": [{
    "Project": "DEMO",
    "Mission": "EX_42",
    "Lane": "020_CL_TEST",
    "At": "2026-12-25",
    "Stage": "controle",
    "Summary": "Trois lignes attendues et trois lignes retrouvées sur le jeu fictif.",
    "Source": "C:/Exemple/controle.md",
    "Digest": "REMPLACER_PAR_LES_64_CARACTERES_HEXADECIMAUX"
  }]
}
```

Calculez l’empreinte avec `(Get-FileHash -LiteralPath C:\Exemple\controle.md -Algorithm SHA256).Hash`. Le fichier source est limité à 8 Mio et la synthèse à 400 caractères. Étapes possibles — `debut`, `constat`, `correctif`, `integration`, `controle`, `resultat`. Une nouvelle empreinte implique une nouvelle relecture du document. Conservez les fichiers de configuration en lieu sûr et ne les publiez jamais.

## Lire les liens

Dans **Projets & IA**, le panneau des liens affiche le sens de chaque référence extraite du champ *bloque_par*. Filtrez par projet et sélectionnez une flèche pour voir les deux états. Le rapprochement porte sur les codes des missions ouvertes. Une mention en texte libre peut être ambiguë, concerner une fiche close ou désigner autre chose. Ne déduisez ni transmission de message ni transfert de responsabilité de ce rapprochement.

## Console MariaDB facultative

Les commandes suivantes sont indépendantes de la supervision habituelle du PC. Le mode serveur ne propose aucune écriture par HTTP. Testez-le sur une base dédiée avec un compte MariaDB limité. Les commandes ci-dessous supposent un terminal PowerShell dans le dossier décompressé, un client MariaDB et un fichier d’options privé hors dépôt (section [client], hôte, base, utilisateur et authentification). Indiquez des chemins absolus, réservés à l’opérateur.

```powershell
.\Mike.exe --export poste-1 | Set-Content -Encoding utf8 mesure.json
$db = @('--maria-client','C:\Outils\mariadb.exe','--database-file')
.\Mike.exe @db 'C:\Config\schema.cnf' --init-db
.\Mike.exe @db 'C:\Config\import.cnf' --import mesure.json
.\Mike.exe @db 'C:\Config\lecture.cnf' --reports-only
```

Le fichier exporté contient seulement un alias choisi (minuscules ASCII, chiffres, tiret ou soulignement, 32 caractères au plus), l’heure Unix UTC et quatre compteurs. Choisissez un alias neutre. Vous gardez la maîtrise du transfert de ce fichier vers le serveur. Le compteur des tâches ayant une alerte est nul au sens SQL si le journal est incomplet. Les mesures d’un poste sont uniques à la seconde, la première est conservée.

Sur Linux, utilisez le runtime ASP.NET Core 10, un client MariaDB local et les fichiers de l’archive. Remplacez l’exécutable Windows par **dotnet Mike.dll**. La console de relevés écoute sur 127.0.0.1:51249. Ne pas l’exposer directement. Fermez la console pour revenir au fonctionnement local.

1. Initialisez une base vide dédiée avec un compte ayant `CREATE` sur cette base.
2. Une fois la table créée, accordez à l’importateur seulement `INSERT` sur `mike_reports` et au lecteur seulement `SELECT` sur cette table. Conservez les fichiers d’options séparés et privés.
3. Depuis la version 0.5.1, l’import traite le doublon MariaDB 1062 (23000) sans écraser la ligne initiale. La version 0.5.0 demandait aussi `UPDATE` et la lecture de la colonne `epoch`. Utilisez la version corrigée pour limiter les droits.

### Rejouer la recette sur une base d’essai

La version 0.5.1 a été testée sous Ubuntu 24.04 x64 avec MariaDB 10.11.14 et ASP.NET Core 10. Le [test automatisé](tests/mariadb.sh) utilise une instance temporaire sans réseau, trois comptes distincts et des données fictives. Il vérifie les refus de droits, l’import, l’affichage HTTP et la restauration dans une deuxième base. Il arrête ses processus et retire son répertoire temporaire.

Depuis les sources, avec un compte ordinaire, le port local 51249 disponible et les outils MariaDB serveur et client, Bash, OpenSSL, Python 3, curl et dotnet dans le PATH, exécutez `bash tests/mariadb.sh /chemin/vers/archive-decompressee`. Le script utilise le client Ubuntu `/usr/bin/mariadb`.

Pour tester à la main, utilisez une base vide réservée à cette recette. Après l’initialisation, importez séparément ces deux relevés JSON, un par fichier.

```json
{"Node":"poste-a","Epoch":1760000000,"Tasks":20,"Running":3,"Check":2,"AlertTasks":4}
```

```json
{"Node":"poste-b","Epoch":1760000001,"Tasks":10,"Running":0,"Check":1,"AlertTasks":null}
```

1. Réimportez le premier fichier avec cinq alertes. Le relevé initial doit garder ses quatre alertes.
2. Supprimez la propriété `Check` du fichier d’essai ou ajoutez un espace dans l’alias. L’import doit échouer avec le code 1.
3. Lancez la console de relevés. Deux lignes doivent apparaître, la plus récente en tête avec la mention « Historique incomplet ». Vérifiez que les routes locales `/tasks` et `/catalog` sont absentes.
4. Arrêtez la console avec Ctrl+C. Conservez la base d’essai à part. La console Windows habituelle peut redémarrer sans accès à MariaDB.

## Compiler depuis les sources

Prérequis pour la supervision réelle — Windows, Planificateur de tâches et SDK .NET 10. Aucune dépendance NuGet supplémentaire.

```powershell
dotnet build -c Release
dotnet run -c Release --no-build -- --test
dotnet run -c Release --no-build
```

La commande de test contrôle le classement, les dates et les fonctions de supervision. Pour démarrer sans ouvrir de navigateur, ajoutez `-- --no-browser` à la dernière commande. Arrêtez le processus avec Ctrl+C dans sa console. Fermer l’onglet laisse le processus actif.

## Données et limites

- Le service écoute sur la boucle locale IPv4, port 51247. Il lit le Planificateur via COM et présente uniquement les noms, dossiers, états, dates et codes. Il ne lance, ne modifie et ne désactive aucune tâche.
- Seules les tâches visibles avec les droits de l’utilisateur sont comptées, hors tâches masquées et arborescence `\Microsoft\Windows`. Un dossier inaccessible peut contenir plusieurs tâches. Le tableau signale les lectures partielles détectées.
- La vue **Mon poste** interroge le poste toutes les 60 secondes. En mode normal, les résultats restent en mémoire, avec un cache de cinq secondes. Les noms de tâches peuvent être sensibles. Utilisez la démo pour une présentation.
- Application locale destinée à un poste de confiance. Les autres processus locaux peuvent interroger le service. Ne l’exposez pas sur le réseau.
- Les scripts lancés hors du Planificateur, la collecte distante, le pilotage des IA et les commandes d’intervention ne sont pas inclus dans cette version.

## Suite envisagée

Comparer le code de sortie au résultat attendu, puis réunir plusieurs postes et suivre les missions entre agents. La vue **Parcours V3** illustre ce dernier objectif avec un exemple fictif.

Pour signaler un problème, décrivez le comportement avec des données anonymisées. Ne joignez aucun journal privé ni identifiant de connexion.
