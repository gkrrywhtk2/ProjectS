# Politique de confidentialité

**Dernière mise à jour : 27 novembre 2026**

Komopirates respecte votre vie privée et se conforme aux lois applicables en matière de protection des données. Cette Politique décrit les données personnelles traitées par notre jeu mobile et ses fonctions en ligne actuels, ainsi que par ce site de documents juridiques, leurs finalités, durées de conservation et vos droits.

## 1. Responsable du traitement et contact

Responsable du traitement : Komopirates (코모파이러츠)

Adresse : 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, République de Corée

Questions relatives à la confidentialité et demandes d’exercice de vos droits : komopirates@gmail.com

## 2. Données personnelles traitées et finalités

Nous traitons un identifiant de compte invité et un identifiant de joueur côté serveur afin d’identifier votre compte et d’authentifier votre utilisation du jeu. Le nom affiché et l’icône de profil que vous choisissez, votre langue et votre région, ainsi que les données de jeu — notamment la progression du tutoriel et des niveaux, les héros, runes, compétences, monnaies et objets détenus, l’historique des récompenses et les classements — servent à enregistrer et restaurer l’état du jeu et à fournir les fonctions de profil et de classement.

Nous utilisons la plateforme de l’application (iOS ou Android), sa version et son numéro de build, le modèle de l’appareil, le code de pays ou de région transmis par l’application, l’heure d’accès et les informations réseau nécessaires aux requêtes de service pour fournir le service, vérifier la compatibilité, diagnostiquer les erreurs, assurer la sécurité et prévenir les abus. Le serveur peut utiliser l’adresse IP d’une requête pour calculer un code de pays ; le mécanisme de recherche du pays ne stocke pas lui-même l’adresse IP.

Si vous choisissez la connexion Google, l’application envoie un jeton d’identification Google au serveur du jeu pour authentifier le compte. Le jeton peut contenir un identifiant de compte Google et des informations telles que l’adresse e-mail si Google les fournit. Après validation de la signature, de l’audience et de la requête, le serveur utilise uniquement une empreinte de l’identifiant Google stable pour associer le compte ; il ne conserve pas le jeton brut ni les informations d’e-mail ou de nom comme données du compte.

Pour vérifier et restaurer les achats Google Play, nous traitons le jeton d’achat, le nom du package de l’application, l’identifiant du produit, l’identifiant de commande, la date et l’état de l’achat, ainsi que le nombre de gemmes attribué. Le jeton est conservé temporairement dans un journal de récupération sur l’appareil jusqu’au règlement. Le serveur vérifie l’achat via Google Play Developer API et stocke une empreinte du jeton ainsi que les états de transaction, d’attribution, de consommation et de remboursement. Le jeton brut en attente de consommation est chiffré sur le serveur puis retiré de la file après consommation. Google Play traite les données de carte ou de compte bancaire ; le serveur du jeu ne les reçoit pas.

Sur Android, l’application actualise les informations de consentement via Google User Messaging Platform (UMP) à chaque lancement et affiche les messages de confidentialité requis avant toute demande publicitaire. Lorsque Google l’exige, les paramètres proposent un accès permettant de rouvrir les options de confidentialité. UMP peut conserver le choix sur l’appareil et transmettre à Google les signaux de consentement nécessaires. Google Mobile Ads SDK peut traiter l’adresse IP et la localisation approximative, les interactions avec l’application et les annonces, les diagnostics, l’identifiant publicitaire et d’autres identifiants de l’appareil. Aucune annonce n’est demandée avant que le parcours de consentement ne l’autorise.

Si vous nous contactez, nous utilisons l’adresse e-mail et le message que vous fournissez pour répondre et traiter votre demande. Ne transmettez pas de données sensibles ni les données personnelles d’une autre personne sauf si cela est nécessaire.

## 3. Sous-traitants et traitements internationaux

Les comptes de jeu et les données de jeu sont traités sur des serveurs exploités avec Amazon Web Services (AWS), notamment Cognito, API Gateway, Lambda et DynamoDB. La région principale de stockage du jeu est Séoul, en République de Corée (ap-northeast-2). AWS traite les données en tant que fournisseur d’infrastructure, dans la mesure nécessaire au fonctionnement du service.

Google traite les informations nécessaires à l’authentification du jeton de connexion et à la vérification des achats Google Play. Les données publicitaires et les choix de consentement peuvent être envoyés à Google via Google Mobile Ads et UMP. Google peut les traiter aux États-Unis et dans d’autres pays conformément à ses politiques et pratiques de conservation. En savoir plus : https://policies.google.com/privacy.

Les données publicitaires envoyées par le SDK Google Mobile Ads sont transférées aux services publicitaires de Google. Les requêtes publicitaires sont transmises sur Internet avec chiffrement. Google peut traiter les informations concernées aux États-Unis et dans d’autres pays où ses services sont exploités. Les informations transférées sont les informations publicitaires décrites à la section 2 ; elles servent à diffuser et mesurer les publicités, à réaliser des analyses et à prévenir les abus. Le traitement intervient lors d’une requête publicitaire ; la conservation et la suppression sont régies par les règles et paramètres de Google. Pour en savoir plus : https://policies.google.com/privacy.

Ce site de documents juridiques n’utilise pas de compte distinct, de formulaire de contact, de publicité, d’outil d’analyse ni de cookies. Pour transmettre une page, AWS CloudFront peut traiter l’adresse IP, l’heure de la requête, le chemin demandé et des informations sur le navigateur. Le stockage standard des journaux d’accès n’est pas activé sur ce site.

## 4. Conservation et suppression

Nous conservons les informations de compte, de profil et de progression tant que le compte est actif. Une période de grâce de sept jours s’applique après une demande de suppression du compte. Une connexion au même compte pendant cette période annule la demande. À l’issue des sept jours, la procédure de suppression du compte, des données de progression et des résultats de classement commence.

Une quantité minimale d’informations d’identification peut être conservée séparément afin de protéger le service et d’empêcher le rattachement d’un compte supprimé. Nous ne l’utilisons que dans la mesure nécessaire pour empêcher la récupération ou la réinscription d’un compte ou prévenir les abus, et la supprimons lorsque cette finalité prend fin. Les informations dont la conservation est imposée par la loi sont stockées séparément pendant la durée légale.

Les journaux opérationnels sont conservés selon les paramètres AWS propres à chaque service. Les journaux actuels de l’API de production pour l’authentification des comptes invités sont conservés 14 jours, ceux de l’API de saison des boss 90 jours et ceux du traitement des achats Google Play 30 jours. Certains groupes temporaires de journaux de diagnostic n’ont pas d’expiration automatique et nécessitent un examen et un nettoyage manuels. Les demandes par e-mail sont conservées pendant la durée nécessaire à leur traitement et aux litiges associés, sauf si la loi impose une durée plus longue.

À l’expiration de la durée de conservation ou lorsque les données ne sont plus nécessaires à leur finalité, nous les détruisons rapidement de manière à empêcher leur récupération. Les informations conservées en vertu de la loi sont stockées et gérées séparément des autres données personnelles.

## 5. Vos droits et ceux de vos représentants légaux

Vous pouvez demander l’accès à vos données personnelles, leur rectification ou leur suppression, ou la limitation de leur traitement. Vous pouvez demander la suppression de votre compte dans le jeu ou envoyer votre demande à komopirates@gmail.com. Nous pouvons demander le minimum d’informations nécessaire pour vérifier votre identité et répondrons selon les procédures et délais prévus par la loi applicable.

Le jeu est destiné aux personnes âgées de 13 ans et plus. L’application actuelle ne recueille pas les dates de naissance, ne vérifie pas l’âge et ne propose pas de procédure intégrée pour vérifier le consentement du représentant légal. En Corée du Sud, le traitement des données personnelles d’enfants de moins de 14 ans peut exiger ce consentement, y compris pour les utilisateurs de 13 ans. Le paramétrage de l’audience ou une classification tous publics ne remplace pas ce consentement.

## 6. Mesures de sécurité

Komopirates limite les autorisations d’accès au strict nécessaire, chiffre les communications avec les serveurs et applique le chiffrement et des contrôles d’accès aux espaces de stockage cloud. Les personnes responsables gèrent les accès aux données personnelles et les paramètres du service et réalisent les vérifications nécessaires pour prévenir les incidents de sécurité.

## 7. Modifications de cette politique

En cas de changement de la loi, du service ou de nos pratiques de traitement des données, nous publierons la version révisée de cette politique sur ce site. Nous utiliserons également des moyens raisonnables, tels qu’une annonce dans le jeu, pour informer les utilisateurs des changements importants.

---

**Komopirates (코모파이러츠) · 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea**

Contact: [komopirates@gmail.com](mailto:komopirates@gmail.com)
