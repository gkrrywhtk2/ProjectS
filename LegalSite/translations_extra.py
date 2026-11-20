"""Additional complete language versions of the Korean legal documents."""

import copy
from functools import reduce

EXTRA_DOCUMENTS = {
    "es-419": {
        "privacy": {
            "title": "Política de privacidad",
            "intro": "Komopirates valora su privacidad y cumple las leyes de protección de datos aplicables. Esta política explica qué datos personales se tratan mediante los juegos móviles y funciones en línea de Komopirates, así como este sitio de documentos legales, con qué fines, durante cuánto tiempo y qué derechos tiene usted. Describe el servicio previsto para su lanzamiento en tiendas. La versión de prueba interna actual usa un entorno de desarrollo y ajustes de anuncios de prueba, por lo que algunas funciones y prácticas de conservación pueden diferir de la versión de lanzamiento.",
            "sections": [
                ("1. Responsable y contacto", [
                    "Responsable del tratamiento: Komopirates (코모파이러츠)",
                    "Domicilio: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, República de Corea",
                    "Consultas sobre privacidad y solicitudes de derechos: komopirates@gmail.com",
                ]),
                ("2. Datos personales que tratamos y finalidades", [
                    "Tratamos un identificador de cuenta de invitado y un ID de jugador del servidor para identificar su cuenta y autenticar el uso del juego. El nombre visible y el icono de perfil que elija, el idioma y la región, y los datos de juego —como el progreso del tutorial y las fases, héroes, runas, habilidades, monedas e ítems disponibles, historial de recompensas y clasificaciones— se usan para guardar y restaurar el estado de juego y ofrecer funciones de perfil y clasificación.",
                    "Usamos la plataforma de la aplicación (iOS o Android), la versión y compilación, el modelo del dispositivo, el código de país o región enviado por la aplicación, la hora de acceso y la información de red necesaria para atender solicitudes, con el fin de prestar el servicio, comprobar compatibilidad, diagnosticar errores, mantener la seguridad y prevenir abusos. El servidor puede usar la dirección IP de una solicitud para calcular un código de país; el código de consulta de país no guarda por sí mismo la dirección IP.",
                    "Cuando haya anuncios con recompensa, Google Mobile Ads SDK gestiona las solicitudes y la reproducción de anuncios. El SDK puede recopilar y transmitir automáticamente la dirección IP, interacciones con anuncios dentro de la aplicación (como abrirla, tocar la pantalla o ver anuncios), datos de diagnóstico e identificadores del dispositivo o de la cuenta, como el ID de publicidad y el App Set ID. Google puede usar estos datos para mostrar anuncios, medir el rendimiento de los anuncios y de la aplicación, realizar análisis y prevenir abusos. Las recompensas publicitarias se registran en los datos de progreso del juego.",
                    "Si se comunica con nosotros, usamos la dirección de correo electrónico y el mensaje que proporcione para responder y atender su solicitud. No envíe datos sensibles ni datos personales de otra persona salvo que sea necesario.",
                    "Si el servicio de lanzamiento añade inicio de sesión de terceros, pagos u otra función de terceros, actualizaremos esta política con los datos, finalidades, proveedores y períodos de conservación correspondientes antes de ofrecerla. Si se ofrecen pagos, Apple App Store o Google Play procesa la información de pago; Komopirates solo trata los identificadores de transacción necesarios para verificar el pago y entregar el artículo comprado.",
                ]),
                ("3. Encargados y tratamiento internacional", [
                    "Las cuentas y los datos de juego se tratan en servidores operados con Amazon Web Services (AWS), incluidos Cognito, API Gateway, Lambda y DynamoDB. La región principal de almacenamiento del juego es Seúl, República de Corea (ap-northeast-2). AWS trata datos como proveedor de infraestructura en la medida necesaria para operar el servicio.",
                    "Los datos publicitarios enviados mediante Google Mobile Ads SDK se transfieren a los servicios de publicidad de Google. Las solicitudes de anuncios se transmiten por Internet mediante cifrado. Google puede tratar información relacionada en Estados Unidos y otros países donde opera sus servicios. La información transferida es la información publicitaria descrita en la sección 2 y se usa para mostrar y medir anuncios, realizar análisis y prevenir abusos. El tratamiento ocurre al solicitar un anuncio; la conservación y eliminación se rigen por las políticas y ajustes de Google. Más información: https://policies.google.com/privacy.",
                    "Este sitio de documentos legales no usa una cuenta independiente, formulario de contacto, publicidad, herramientas de análisis ni cookies. Para entregar una página, AWS CloudFront puede tratar la dirección IP, la hora de la solicitud, la ruta solicitada y datos del navegador. El almacenamiento estándar de registros de acceso no está habilitado para este sitio.",
                ]),
                ("4. Conservación y eliminación", [
                    "Conservamos la información de cuenta, perfil y progreso mientras la cuenta esté activa. Tras solicitar la eliminación de la cuenta, se aplica un período de gracia de siete días. Si inicia sesión en la misma cuenta durante ese período, la solicitud se cancela. Una vez transcurridos los siete días, comienza el proceso de eliminación de la cuenta, el progreso del juego y los registros de clasificación.",
                    "Podemos conservar por separado una cantidad mínima de datos identificativos para proteger el servicio y evitar volver a vincular una cuenta eliminada. Solo los usamos cuando es necesario para impedir la recuperación o el nuevo registro de la cuenta o para prevenir abusos, y los eliminamos cuando termina esa finalidad. La información que debamos conservar por ley se guarda separada durante el período legal correspondiente.",
                    "Recopilamos registros de operación del servidor para investigar errores e incidentes de seguridad y, según la configuración actual del servidor del juego, se eliminan automáticamente en un máximo de 14 días. Eliminamos las consultas por correo después del tiempo necesario para atenderlas y resolver disputas relacionadas, salvo que la ley exija conservarlas durante más tiempo.",
                    "Cuando vence el período de conservación o los datos dejan de ser necesarios para su finalidad, los destruimos sin demora de forma que no puedan recuperarse. La información que debamos conservar por ley se almacena y gestiona separada de los demás datos personales.",
                ]),
                ("5. Derechos de las personas usuarias y sus representantes legales", [
                    "Puede solicitar acceso, rectificación o eliminación de sus datos personales, o limitar su tratamiento. Puede solicitar la eliminación de la cuenta en el juego o enviar su solicitud a komopirates@gmail.com. Es posible que pidamos los datos mínimos necesarios para verificar su identidad y responderemos conforme a los procedimientos y plazos de la legislación aplicable.",
                    "Cuando la ley exija consentimiento para tratar datos personales de menores de 14 años, obtendremos y verificaremos el consentimiento de su representante legal. Este podrá ejercer en nombre del menor los derechos de acceso, rectificación, eliminación y limitación. La clasificación de todas las edades de una tienda no sustituye el consentimiento del representante legal para el tratamiento de datos personales.",
                ]),
                ("6. Medidas de seguridad", [
                    "Komopirates limita los permisos de acceso a lo necesario, cifra las comunicaciones con el servidor y aplica cifrado y controles de acceso a los almacenes de datos en la nube. El personal responsable administra el acceso a datos personales y los ajustes del servicio y realiza las comprobaciones necesarias para prevenir incidentes de seguridad.",
                ]),
                ("7. Cambios a esta política", [
                    "Si cambian las leyes, el servicio o nuestras prácticas de tratamiento de datos, publicaremos la política revisada en este sitio. También usaremos medios razonables, como avisos dentro del juego, para comunicar a las personas usuarias los cambios importantes.",
                ]),
            ],
        },
        "terms": {
            "title": "Términos del servicio",
            "intro": "Estos términos establecen las condiciones de uso de los juegos móviles y las funciones en línea relacionadas que ofrece Komopirates, así como los derechos, deberes y responsabilidades de las personas usuarias y Komopirates. Describen el servicio previsto para su lanzamiento en tiendas; las versiones internas de prueba pueden estar sujetas a avisos de prueba separados.",
            "sections": [
                ("Artículo 1. Finalidad y alcance", [
                    "Estos términos se aplican al uso de los juegos móviles y los servicios en línea relacionados (el «Servicio») que ofrece Komopirates (코모파이러츠, la «Empresa»).",
                    "Antes de instalar o usar el Servicio, revise estos términos y la Política de privacidad. Si continúa usando el Servicio, se entenderá que acepta estos términos en la medida permitida por la legislación aplicable. Si una pantalla solicita su aceptación por separado, deberá completar ese paso para usar el Servicio.",
                ]),
                ("Artículo 2. Requisitos y cuentas", [
                    "La clasificación por edad del Servicio en las tiendas es para todas las edades (3+). Esta clasificación organiza el contenido de la tienda y no determina la capacidad legal de una persona ni sustituye el consentimiento de un representante legal que pueda exigirse para tratar datos personales. Las personas menores de edad deben obtener el consentimiento que exija la ley aplicable antes de usar el Servicio.",
                    "El Servicio puede usar una cuenta de invitado para identificarle y guardar los datos de juego. Como los identificadores de invitado pueden guardarse en su dispositivo, al eliminar la aplicación, restablecer el dispositivo o cambiar de dispositivo, quizá no sea posible recuperar la cuenta o el progreso. Si se ofrece una función de vinculación de cuentas que permita recuperarlos, siga sus instrucciones.",
                    "Usted es responsable de administrar su cuenta y dispositivo. No puede compartir su cuenta con otra persona ni usarla indebidamente.",
                ]),
                ("Artículo 3. Servicio y contenido del juego", [
                    "El Servicio incluye las funciones descritas en el juego, como jugar, guardar la cuenta y el progreso, mostrar perfiles y clasificaciones, ver anuncios con recompensa y recibir recompensas por verlos. Las funciones disponibles pueden variar según el dispositivo, sistema operativo, región y estado del servicio.",
                    "Las monedas, ítems, héroes, runas, habilidades y demás contenido digital del juego se ofrecen para usarse dentro del Servicio. Salvo que se indique lo contrario, no tienen valor en efectivo y no pueden canjearse por dinero, transferirse a otra cuenta ni venderse. Si se ofrece contenido de pago, el precio, las condiciones de entrega y el método de reembolso o cancelación se indicarán en la pantalla de compra y conforme a las políticas de la tienda correspondiente, respetando los derechos que otorgue la ley.",
                    "Cuando se confirma el reembolso de gemas compradas, se descuentan de tu cuenta las gemas otorgadas por esa compra. Si ya las has gastado y tu saldo es insuficiente, tu saldo de gemas puede quedar en negativo. Los reembolsos y los descuentos de gemas se rigen por la legislación aplicable y las políticas de la tienda correspondiente.",
                    "Las recompensas por ver anuncios dependen de la respuesta del proveedor de anuncios y de la verificación del Servicio. Si un anuncio no se reproduce o no recibe una recompensa, escriba a komopirates@gmail.com.",
                ]),
                ("Artículo 4. Obligaciones de las personas usuarias", [
                    "Debe cumplir la legislación aplicable, estos términos y los avisos del juego. No puede infringir los derechos o la privacidad de otras personas; usar trampas, software modificado o automatización; aprovecharse de cuentas, clasificaciones, recompensas o sistemas de pago; ni interferir en los servidores o en el acceso de otras personas al Servicio.",
                    "No incluya datos personales, como información de contacto o domicilio que pueda identificarle a usted o a otra persona, en nombres de perfil u otros datos visibles para otras personas. Si la Empresa detecta una infracción, podrá adoptar las medidas necesarias para proteger el Servicio.",
                ]),
                ("Artículo 5. Cambios e interrupciones del Servicio", [
                    "La Empresa puede modificar o suspender temporalmente todo o parte del Servicio por actualizaciones, mantenimiento, medidas de seguridad, respuesta a incidentes, problemas de comunicación o de plataforma, o necesidades operativas. Si un cambio o cierre previsto afecta de forma importante a las personas usuarias, lo comunicará con antelación mediante un aviso en el juego o en la pantalla del Servicio cuando sea posible.",
                    "Si se cierra el Servicio, la Empresa informará cómo se tratarán los contenidos de pago y las monedas restantes conforme a la legislación aplicable y a las políticas de la tienda correspondiente.",
                ]),
                ("Artículo 6. Restricción de cuentas y baja", [
                    "Puede solicitar la baja en los ajustes del juego o escribir a komopirates@gmail.com. Tras la solicitud se aplica un período de gracia de siete días; después comienza el proceso de eliminación de la cuenta, el progreso del juego y los registros de clasificación. Si inicia sesión en la misma cuenta durante ese período, se cancela la solicitud. Una vez completada la eliminación, la cuenta y los datos de juego no se pueden recuperar. Podemos conservar por separado los datos cuya conservación exija la ley y la información mínima necesaria para la seguridad y la prevención de abusos.",
                    "Si incumple estos términos o la legislación aplicable, o crea un riesgo grave para la operación o seguridad del Servicio, la Empresa podrá emitir una advertencia, limitar funciones, suspender la cuenta o resolver el contrato de uso según la gravedad y urgencia. Cuando sea posible, indicará el motivo y cómo presentar una reclamación.",
                ]),
                ("Artículo 7. Propiedad intelectual", [
                    "Los derechos sobre el Servicio y sus códigos de juego, pantallas, personajes, gráficos, música, textos y marcas pertenecen a la Empresa o a sus legítimos titulares. Solo puede usar el Servicio y su contenido en la medida necesaria para jugar personalmente. No puede copiar, distribuir, modificar ni venderlos sin autorización previa del titular o sin que lo permita la ley.",
                ]),
                ("Artículo 8. Protección de datos personales", [
                    "La Empresa trata los datos personales conforme a la Política de privacidad y la legislación aplicable. Puede consultar la Política de privacidad antes de usar el Servicio.",
                ]),
                ("Artículo 9. Responsabilidad y ley aplicable", [
                    "La Empresa procurará prestar el Servicio de forma estable en la medida permitida por la legislación aplicable. Estos términos no limitan la responsabilidad por daños causados intencionalmente o por negligencia de la Empresa ni los derechos que la ley garantiza a las personas consumidoras.",
                    "Estos términos se interpretan conforme a las leyes de la República de Corea. Las controversias relacionadas con el Servicio se resolverán ante la autoridad o el tribunal competente conforme a la legislación aplicable.",
                ]),
                ("Artículo 10. Empresa y contacto", [
                    "Empresa: Komopirates (코모파이러츠)",
                    "Domicilio: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, República de Corea",
                    "Contacto: komopirates@gmail.com",
                ]),
            ],
        },
    },
    "fr": {
        "privacy": {
            "title": "Politique de confidentialité",
            "intro": "Komopirates respecte votre vie privée et se conforme aux lois applicables en matière de protection des données. Cette politique explique quelles données personnelles sont traitées par les jeux mobiles et les fonctionnalités en ligne de Komopirates, ainsi que par ce site de documents juridiques, à quelles fins, pendant combien de temps et quels sont vos droits. Elle décrit le service prévu pour sa sortie sur les boutiques d’applications. La version de test interne actuelle utilise un environnement de développement et des paramètres publicitaires de test ; certaines fonctionnalités et durées de conservation peuvent donc différer de la version publiée.",
            "sections": [
                ("1. Responsable du traitement et contact", [
                    "Responsable du traitement : Komopirates (코모파이러츠)",
                    "Adresse : 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, République de Corée",
                    "Questions relatives à la confidentialité et demandes d’exercice de vos droits : komopirates@gmail.com",
                ]),
                ("2. Données personnelles traitées et finalités", [
                    "Nous traitons un identifiant de compte invité et un identifiant de joueur côté serveur afin d’identifier votre compte et d’authentifier votre utilisation du jeu. Le nom affiché et l’icône de profil que vous choisissez, votre langue et votre région, ainsi que les données de jeu — notamment la progression du tutoriel et des niveaux, les héros, runes, compétences, monnaies et objets détenus, l’historique des récompenses et les classements — servent à enregistrer et restaurer l’état du jeu et à fournir les fonctions de profil et de classement.",
                    "Nous utilisons la plateforme de l’application (iOS ou Android), sa version et son numéro de build, le modèle de l’appareil, le code de pays ou de région transmis par l’application, l’heure d’accès et les informations réseau nécessaires aux requêtes de service pour fournir le service, vérifier la compatibilité, diagnostiquer les erreurs, assurer la sécurité et prévenir les abus. Le serveur peut utiliser l’adresse IP d’une requête pour calculer un code de pays ; le mécanisme de recherche du pays ne stocke pas lui-même l’adresse IP.",
                    "Lorsque des publicités avec récompense sont proposées, le SDK Google Mobile Ads gère les requêtes et la lecture des publicités. Le SDK peut collecter et transmettre automatiquement l’adresse IP, les interactions publicitaires dans l’application (par exemple l’ouverture de l’application, les appuis à l’écran et les vues de publicités), des données de diagnostic et des identifiants de l’appareil ou du compte, tels que l’identifiant publicitaire et l’App Set ID. Google peut utiliser ces données pour diffuser des publicités, mesurer les performances des publicités et de l’application, réaliser des analyses et prévenir les abus. Les récompenses publicitaires sont enregistrées dans les données de progression du jeu.",
                    "Si vous nous contactez, nous utilisons l’adresse e-mail et le message que vous fournissez pour répondre et traiter votre demande. Ne transmettez pas de données sensibles ni les données personnelles d’une autre personne sauf si cela est nécessaire.",
                    "Si la version de lancement ajoute une connexion par un tiers, des paiements ou une autre fonctionnalité tierce, nous mettrons à jour cette politique avant de la proposer afin d’indiquer les données, finalités, prestataires et durées de conservation concernés. Si des paiements sont proposés, Apple App Store ou Google Play traite les informations de paiement ; Komopirates ne traite que les identifiants de transaction nécessaires à la vérification du paiement et à l’attribution de l’article acheté.",
                ]),
                ("3. Sous-traitants et traitements internationaux", [
                    "Les comptes de jeu et les données de jeu sont traités sur des serveurs exploités avec Amazon Web Services (AWS), notamment Cognito, API Gateway, Lambda et DynamoDB. La région principale de stockage du jeu est Séoul, en République de Corée (ap-northeast-2). AWS traite les données en tant que fournisseur d’infrastructure, dans la mesure nécessaire au fonctionnement du service.",
                    "Les données publicitaires envoyées par le SDK Google Mobile Ads sont transférées aux services publicitaires de Google. Les requêtes publicitaires sont transmises sur Internet avec chiffrement. Google peut traiter les informations concernées aux États-Unis et dans d’autres pays où ses services sont exploités. Les informations transférées sont les informations publicitaires décrites à la section 2 ; elles servent à diffuser et mesurer les publicités, à réaliser des analyses et à prévenir les abus. Le traitement intervient lors d’une requête publicitaire ; la conservation et la suppression sont régies par les règles et paramètres de Google. Pour en savoir plus : https://policies.google.com/privacy.",
                    "Ce site de documents juridiques n’utilise pas de compte distinct, de formulaire de contact, de publicité, d’outil d’analyse ni de cookies. Pour transmettre une page, AWS CloudFront peut traiter l’adresse IP, l’heure de la requête, le chemin demandé et des informations sur le navigateur. Le stockage standard des journaux d’accès n’est pas activé sur ce site.",
                ]),
                ("4. Conservation et suppression", [
                    "Nous conservons les informations de compte, de profil et de progression tant que le compte est actif. Une période de grâce de sept jours s’applique après une demande de suppression du compte. Une connexion au même compte pendant cette période annule la demande. À l’issue des sept jours, la procédure de suppression du compte, des données de progression et des résultats de classement commence.",
                    "Une quantité minimale d’informations d’identification peut être conservée séparément afin de protéger le service et d’empêcher le rattachement d’un compte supprimé. Nous ne l’utilisons que dans la mesure nécessaire pour empêcher la récupération ou la réinscription d’un compte ou prévenir les abus, et la supprimons lorsque cette finalité prend fin. Les informations dont la conservation est imposée par la loi sont stockées séparément pendant la durée légale.",
                    "Les journaux d’exploitation du serveur sont recueillis pour examiner les erreurs et les problèmes de sécurité et, selon la configuration actuelle du serveur de jeu, sont automatiquement supprimés au plus tard après 14 jours. Les demandes envoyées par e-mail sont supprimées après la période nécessaire à leur traitement et à la résolution des litiges associés, sauf si la loi impose une conservation plus longue.",
                    "À l’expiration de la durée de conservation ou lorsque les données ne sont plus nécessaires à leur finalité, nous les détruisons rapidement de manière à empêcher leur récupération. Les informations conservées en vertu de la loi sont stockées et gérées séparément des autres données personnelles.",
                ]),
                ("5. Vos droits et ceux de vos représentants légaux", [
                    "Vous pouvez demander l’accès à vos données personnelles, leur rectification ou leur suppression, ou la limitation de leur traitement. Vous pouvez demander la suppression de votre compte dans le jeu ou envoyer votre demande à komopirates@gmail.com. Nous pouvons demander le minimum d’informations nécessaire pour vérifier votre identité et répondrons selon les procédures et délais prévus par la loi applicable.",
                    "Lorsque le consentement est requis pour traiter les données personnelles d’un enfant de moins de 14 ans, nous obtenons et vérifions le consentement de son représentant légal. Celui-ci peut exercer au nom de l’enfant les droits d’accès, de rectification, de suppression et de limitation. Une classification « tous publics » de la boutique ne remplace pas le consentement du représentant légal requis pour le traitement de données personnelles.",
                ]),
                ("6. Mesures de sécurité", [
                    "Komopirates limite les autorisations d’accès au strict nécessaire, chiffre les communications avec les serveurs et applique le chiffrement et des contrôles d’accès aux espaces de stockage cloud. Les personnes responsables gèrent les accès aux données personnelles et les paramètres du service et réalisent les vérifications nécessaires pour prévenir les incidents de sécurité.",
                ]),
                ("7. Modifications de cette politique", [
                    "En cas de changement de la loi, du service ou de nos pratiques de traitement des données, nous publierons la version révisée de cette politique sur ce site. Nous utiliserons également des moyens raisonnables, tels qu’une annonce dans le jeu, pour informer les utilisateurs des changements importants.",
                ]),
            ],
        },
        "terms": {
            "title": "Conditions d’utilisation",
            "intro": "Les présentes conditions définissent les règles d’utilisation des jeux mobiles et des fonctionnalités en ligne associées fournis par Komopirates, ainsi que les droits, obligations et responsabilités des utilisateurs et de Komopirates. Elles décrivent le service prévu pour sa sortie sur les boutiques d’applications ; des avis de test distincts peuvent s’appliquer aux versions de test internes.",
            "sections": [
                ("Article 1. Objet et champ d’application", [
                    "Les présentes conditions s’appliquent à l’utilisation des jeux mobiles et des services en ligne associés (le « Service ») fournis par Komopirates (코모파이러츠, la « Société »).",
                    "Avant d’installer ou d’utiliser le Service, veuillez lire les présentes conditions et la Politique de confidentialité. Si vous continuez à utiliser le Service, vous êtes réputé les avoir acceptées dans la mesure autorisée par la loi applicable. Si un écran vous demande séparément de les accepter, vous devez terminer cette étape pour utiliser le Service.",
                ]),
                ("Article 2. Conditions d’accès et comptes", [
                    "La classification d’âge du Service dans les boutiques est « tous publics » (3+). Cette classification concerne le contenu proposé dans la boutique ; elle ne détermine pas la capacité juridique de l’utilisateur et ne remplace pas le consentement éventuellement requis d’un représentant légal pour le traitement des données personnelles. Les mineurs doivent obtenir tout consentement de leur représentant légal exigé par la loi applicable avant d’utiliser le Service.",
                    "Le Service peut utiliser un compte invité pour vous identifier et enregistrer vos données de jeu. Comme les identifiants du compte invité peuvent être conservés sur votre appareil, la suppression de l’application, la réinitialisation de l’appareil ou le changement d’appareil peut rendre le compte ou la progression irrécupérable. Si une fonction de liaison de compte permettant la récupération est proposée, suivez ses instructions.",
                    "Vous êtes responsable de la gestion de votre compte et de votre appareil. Vous ne pouvez pas partager votre compte avec une autre personne ni l’utiliser de manière abusive.",
                ]),
                ("Article 3. Service et contenu du jeu", [
                    "Le Service comprend les fonctionnalités présentées dans le jeu, telles que le jeu lui-même, l’enregistrement du compte et de la progression, l’affichage des profils et classements, les publicités avec récompense et les récompenses associées. Les fonctionnalités disponibles peuvent varier selon l’appareil, le système d’exploitation, la région et l’état du service.",
                    "Les monnaies, objets, héros, runes, compétences et autres contenus numériques du jeu sont fournis pour être utilisés dans le Service. Sauf indication contraire, ils n’ont aucune valeur monétaire et ne peuvent être échangés contre de l’argent, transférés vers un autre compte ni vendus. Si des contenus payants sont proposés, leur prix, leurs conditions de livraison et les modalités de remboursement ou d’annulation seront indiqués sur l’écran d’achat et conformément aux règles de la boutique concernée, dans le respect des droits accordés par la loi.",
                    "Lorsqu’un remboursement de gemmes achetées est confirmé, les gemmes attribuées pour cet achat sont déduites de votre compte. Si des gemmes ont déjà été dépensées et que votre solde est insuffisant, votre solde de gemmes peut devenir négatif. Les remboursements et les déductions de gemmes sont soumis à la loi applicable et aux règles de la boutique concernée.",
                    "Les récompenses liées au visionnage de publicités dépendent de la réponse du fournisseur publicitaire et de la vérification du Service. Si une publicité ne se lance pas ou si une récompense n’est pas attribuée, contactez komopirates@gmail.com.",
                ]),
                ("Article 4. Obligations des utilisateurs", [
                    "Vous devez respecter la loi applicable, les présentes conditions et les avis publiés dans le jeu. Il est interdit de porter atteinte aux droits ou à la vie privée d’autrui, d’utiliser des triches, logiciels modifiés ou moyens automatisés, d’exploiter des comptes, classements, récompenses ou systèmes de paiement, ou de perturber les serveurs ou l’accès d’autres utilisateurs au Service.",
                    "N’incluez pas dans votre nom de profil ou dans d’autres informations visibles par les utilisateurs des données personnelles, telles que des coordonnées ou une adresse permettant de vous identifier ou d’identifier une autre personne. Si la Société constate une violation, elle peut prendre les mesures nécessaires à la protection du Service.",
                ]),
                ("Article 5. Modifications et interruption du Service", [
                    "La Société peut modifier ou suspendre temporairement tout ou partie du Service pour des mises à jour, opérations de maintenance, mesures de sécurité, interventions en cas d’incident, problèmes de communication ou de plateforme, ou besoins opérationnels. Si une modification ou une fermeture prévue a des conséquences importantes pour les utilisateurs, la Société les en informera à l’avance, dans la mesure du possible, par une annonce dans le jeu ou sur l’écran du Service.",
                    "En cas de fin du Service, la Société indiquera le traitement des contenus payants et des monnaies restantes conformément à la loi applicable et aux règles de la boutique concernée.",
                ]),
                ("Article 6. Restrictions de compte et résiliation", [
                    "Vous pouvez demander la suppression de votre compte dans les paramètres du jeu ou à komopirates@gmail.com. Une période de grâce de sept jours s’applique après la demande ; à son expiration, la procédure de suppression du compte, des données de progression et des résultats de classement commence. Une connexion au même compte pendant cette période annule la demande. Une fois la suppression terminée, le compte et les données de jeu ne peuvent pas être restaurés. Les informations dont la conservation est imposée par la loi et le minimum nécessaire à la sécurité et à la prévention des abus peuvent être conservés séparément.",
                    "Si vous enfreignez les présentes conditions ou la loi applicable, ou créez un risque grave pour le fonctionnement ou la sécurité du Service, la Société peut, selon la gravité et l’urgence, émettre un avertissement, limiter certaines fonctions, suspendre le compte ou résilier le contrat d’utilisation. Lorsque cela est possible, elle indiquera le motif et la procédure de contestation.",
                ]),
                ("Article 7. Propriété intellectuelle", [
                    "Les droits relatifs au Service et à ses codes de jeu, écrans, personnages, graphismes, musiques, textes et marques appartiennent à la Société ou à leurs titulaires légitimes. Vous ne pouvez utiliser le Service et son contenu que dans la mesure nécessaire à un usage personnel du jeu. Toute copie, distribution, modification ou vente est interdite sans l’autorisation préalable du titulaire ou en dehors des exceptions prévues par la loi.",
                ]),
                ("Article 8. Protection des données personnelles", [
                    "La Société traite les données personnelles conformément à la Politique de confidentialité et à la loi applicable. Vous pouvez consulter la Politique de confidentialité avant d’utiliser le Service.",
                ]),
                ("Article 9. Responsabilité et droit applicable", [
                    "La Société s’efforce de fournir le Service de manière stable dans les limites autorisées par la loi applicable. Les présentes conditions ne limitent ni la responsabilité de la Société pour les dommages causés intentionnellement ou par négligence ni les droits garantis aux consommateurs par la loi.",
                    "Les présentes conditions sont interprétées conformément au droit de la République de Corée. Tout litige relatif au Service sera porté devant l’autorité ou le tribunal compétent conformément à la loi applicable.",
                ]),
                ("Article 10. Société et contact", [
                    "Société : Komopirates (코모파이러츠)",
                    "Adresse : 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, République de Corée",
                    "Contact : komopirates@gmail.com",
                ]),
            ],
        },
    },
    "pt-BR": {
        "privacy": {
            "title": "Política de Privacidade",
            "intro": "A Komopirates respeita sua privacidade e cumpre as leis de proteção de dados aplicáveis. Esta Política explica quais dados pessoais são tratados pelos jogos para dispositivos móveis e recursos on-line da Komopirates e por este site de documentos legais, para quais finalidades, por quanto tempo e quais são seus direitos. Ela descreve o serviço planejado para lançamento nas lojas. A versão interna de teste atual usa um ambiente de desenvolvimento e configurações de anúncios de teste; por isso, alguns recursos e práticas de retenção podem ser diferentes da versão de lançamento.",
            "sections": [
                ("1. Controlador e contato", [
                    "Controlador de dados: Komopirates (코모파이러츠)",
                    "Endereço: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, República da Coreia",
                    "Dúvidas sobre privacidade e solicitações de direitos: komopirates@gmail.com",
                ]),
                ("2. Dados pessoais tratados e finalidades", [
                    "Tratamos um identificador de conta de convidado e um ID de jogador no servidor para identificar sua conta e autenticar o uso do jogo. O nome de exibição e o ícone de perfil escolhidos por você, idioma e região e dados de jogo — como progresso do tutorial e das fases, heróis, runas, habilidades, moedas e itens disponíveis, histórico de resgate de recompensas e classificações — são usados para salvar e restaurar o estado do jogo e oferecer recursos de perfil e classificação.",
                    "Usamos a plataforma do aplicativo (iOS ou Android), versão e build do aplicativo, modelo do dispositivo, código de país ou região enviado pelo aplicativo, horário de acesso e informações de rede necessárias às solicitações do serviço para fornecer o serviço, verificar compatibilidade, diagnosticar erros, manter a segurança e prevenir abusos. O servidor pode usar o endereço IP de uma solicitação para calcular um código de país; o próprio recurso de consulta de país não armazena o endereço IP.",
                    "Quando anúncios com recompensa estiverem disponíveis, o Google Mobile Ads SDK processará as solicitações e a reprodução dos anúncios. O SDK poderá coletar e transmitir automaticamente endereço IP, interações com anúncios dentro do aplicativo (como abertura do aplicativo, toques na tela e visualizações de anúncios), informações de diagnóstico e identificadores do dispositivo ou da conta, como o ID de publicidade e o App Set ID. O Google poderá usar essas informações para exibir anúncios, medir o desempenho dos anúncios e do aplicativo, fazer análises e prevenir abusos. As recompensas de anúncios são registradas nos dados de progresso do jogo.",
                    "Se você entrar em contato conosco, usaremos o endereço de e-mail e a mensagem fornecidos para responder e atender à solicitação. Não envie informações sensíveis nem dados pessoais de outra pessoa, salvo se necessário.",
                    "Se o serviço de lançamento incluir login de terceiros, pagamentos ou outro recurso de terceiros, atualizaremos esta Política com os dados, finalidades, prestadores e períodos de retenção pertinentes antes de oferecer esse recurso. Se houver pagamentos, a Apple App Store ou o Google Play processará as informações de pagamento; a Komopirates tratará somente os identificadores de transação necessários para verificar o pagamento e entregar o item comprado.",
                ]),
                ("3. Operadores e tratamento internacional", [
                    "As contas e os dados de jogo são tratados em servidores operados com a Amazon Web Services (AWS), incluindo Cognito, API Gateway, Lambda e DynamoDB. A principal região de armazenamento do jogo é Seul, República da Coreia (ap-northeast-2). A AWS trata dados como provedora de infraestrutura, na medida necessária para operar o serviço.",
                    "Os dados de publicidade enviados pelo Google Mobile Ads SDK são transferidos para os serviços de publicidade do Google. As solicitações de anúncios são transmitidas pela internet com criptografia. O Google poderá tratar informações relacionadas nos Estados Unidos e em outros países onde opera serviços. As informações transferidas são as informações de publicidade descritas na seção 2, para exibição e medição de anúncios, análises e prevenção de abusos. O tratamento ocorre quando um anúncio é solicitado; a retenção e a exclusão seguem as políticas e configurações do Google. Mais informações: https://policies.google.com/privacy.",
                    "Este site de documentos legais não usa conta separada, formulário de contato, publicidade, ferramentas de análise ou cookies. Para entregar uma página, o AWS CloudFront poderá tratar endereço IP, horário e caminho da solicitação e informações do navegador. O armazenamento padrão de logs de acesso não está habilitado neste site.",
                ]),
                ("4. Retenção e exclusão", [
                    "Mantemos as informações da conta, do perfil e do progresso do jogo enquanto a conta estiver ativa. Após uma solicitação de exclusão da conta, aplica-se um período de carência de sete dias. Se você entrar novamente na mesma conta durante esse período, a solicitação será cancelada. Depois de sete dias, iniciaremos o processo de exclusão da conta, dos dados de progresso do jogo e dos registros de classificação.",
                    "Uma quantidade mínima de informações de identificação poderá ser armazenada separadamente para proteger o serviço e impedir que uma conta excluída seja vinculada novamente. Usaremos essas informações somente quando necessário para evitar recuperação ou novo cadastro da conta ou prevenir abusos, e as excluiremos quando essa finalidade terminar. As informações que precisarmos manter por lei serão armazenadas separadamente pelo período legal exigido.",
                    "Coletamos logs de operação do servidor para investigar erros e problemas de segurança e, conforme a configuração atual do servidor do jogo, eles são excluídos automaticamente em até 14 dias. Excluímos consultas por e-mail após o período necessário para atendê-las e tratar disputas relacionadas, salvo se a lei exigir retenção por mais tempo.",
                    "Quando o período de retenção terminar ou as informações deixarem de ser necessárias para a finalidade, nós as destruiremos sem demora de modo que não possam ser recuperadas. Informações mantidas por obrigação legal serão armazenadas e gerenciadas separadamente dos demais dados pessoais.",
                ]),
                ("5. Seus direitos e os de representantes legais", [
                    "Você pode solicitar acesso, correção ou exclusão de seus dados pessoais ou a limitação do tratamento. Pode solicitar a exclusão da conta no jogo ou enviar o pedido para komopirates@gmail.com. Poderemos solicitar o mínimo de informações necessário para confirmar sua identidade e responderemos conforme os procedimentos e prazos da lei aplicável.",
                    "Quando o consentimento for necessário para tratar dados pessoais de crianças menores de 14 anos, obteremos e verificaremos o consentimento do representante legal. O representante legal poderá exercer em nome da criança os direitos de acesso, correção, exclusão e limitação. A classificação indicativa para todas as idades de uma loja não substitui o consentimento do representante legal para o tratamento de dados pessoais.",
                ]),
                ("6. Medidas de segurança", [
                    "A Komopirates limita as permissões de acesso ao necessário, criptografa as comunicações com os servidores e aplica criptografia e controles de acesso aos armazenamentos de dados em nuvem. Os responsáveis administram o acesso aos dados pessoais e às configurações do serviço e fazem as verificações necessárias para prevenir incidentes de segurança.",
                ]),
                ("7. Alterações nesta Política", [
                    "Se as leis, o serviço ou nossas práticas de tratamento de dados mudarem, publicaremos a Política revisada neste site. Também usaremos meios razoáveis, como avisos dentro do jogo, para comunicar alterações importantes aos usuários.",
                ]),
            ],
        },
        "terms": {
            "title": "Termos de Serviço",
            "intro": "Estes Termos definem as condições de uso dos jogos para dispositivos móveis e dos recursos on-line relacionados oferecidos pela Komopirates, além dos direitos, deveres e responsabilidades dos usuários e da Komopirates. Eles descrevem o serviço planejado para lançamento nas lojas; versões internas de teste podem estar sujeitas a avisos de teste separados.",
            "sections": [
                ("Artigo 1. Finalidade e abrangência", [
                    "Estes Termos se aplicam ao uso dos jogos para dispositivos móveis e dos serviços on-line relacionados (o “Serviço”) oferecidos pela Komopirates (코모파이러츠, a “Empresa”).",
                    "Antes de instalar ou usar o Serviço, leia estes Termos e a Política de Privacidade. Se continuar usando o Serviço, será considerado que você aceitou estes Termos na medida permitida pela lei aplicável. Se uma tela solicitar aceitação separada, você deverá concluir essa etapa para usar o Serviço.",
                ]),
                ("Artigo 2. Elegibilidade e contas", [
                    "A classificação etária do Serviço nas lojas é Livre para todos (3+). Essa classificação organiza o conteúdo da loja e não determina a capacidade legal do usuário nem substitui eventual consentimento de representante legal exigido para o tratamento de dados pessoais. Menores de idade devem obter o consentimento do representante legal exigido pela lei aplicável antes de usar o Serviço.",
                    "O Serviço poderá usar uma conta de convidado para identificar você e salvar seus dados de jogo. Como os identificadores da conta de convidado podem ficar armazenados no dispositivo, excluir o aplicativo, redefinir ou trocar o dispositivo pode tornar irrecuperáveis a conta ou o progresso. Se houver um recurso de vinculação de conta que permita recuperação, siga as instruções desse recurso.",
                    "Você é responsável por administrar sua conta e seu dispositivo. Não pode compartilhar a conta com outra pessoa nem usá-la de forma indevida.",
                ]),
                ("Artigo 3. Serviço e conteúdo do jogo", [
                    "O Serviço inclui os recursos descritos no jogo, como jogar, salvar a conta e o progresso, exibir perfis e classificações, anúncios com recompensa e recompensas por assistir a anúncios. Os recursos disponíveis podem variar conforme o dispositivo, o sistema operacional, a região e o estado do serviço.",
                    "Moedas, itens, heróis, runas, habilidades e outros conteúdos digitais do jogo são fornecidos para uso dentro do Serviço. Salvo indicação diferente, não têm valor em dinheiro e não podem ser trocados por dinheiro, transferidos para outra conta ou vendidos. Se houver conteúdo pago, o preço, as condições de entrega e o método de reembolso ou cancelamento serão informados na tela de compra e conforme as políticas da loja aplicável, respeitando os direitos previstos em lei.",
                    "Quando o reembolso de gemas compradas for confirmado, as gemas concedidas por essa compra serão descontadas da conta. Se as gemas já tiverem sido gastas e o saldo for insuficiente, o saldo de gemas poderá ficar negativo. Os reembolsos e os descontos de gemas estão sujeitos à legislação aplicável e às políticas da loja correspondente.",
                    "As recompensas por assistir a anúncios dependem da resposta do provedor de anúncios e da verificação do Serviço. Se um anúncio não for exibido ou uma recompensa não for concedida, escreva para komopirates@gmail.com.",
                ]),
                ("Artigo 4. Obrigações dos usuários", [
                    "Você deve cumprir a lei aplicável, estes Termos e os avisos dentro do jogo. Não pode violar os direitos ou a privacidade de outras pessoas; usar trapaças, software modificado ou automação; explorar contas, classificações, recompensas ou sistemas de pagamento; nem interferir nos servidores ou no acesso de outros usuários ao Serviço.",
                    "Não inclua informações pessoais, como contato ou endereço que possam identificar você ou outra pessoa, em nomes de perfil ou outros dados visíveis a outros usuários. Se confirmar uma violação, a Empresa poderá tomar as medidas necessárias para proteger o Serviço.",
                ]),
                ("Artigo 5. Alterações e interrupção do Serviço", [
                    "A Empresa poderá alterar ou suspender temporariamente todo ou parte do Serviço por atualizações, manutenção, medidas de segurança, resposta a incidentes, problemas de comunicação ou plataforma ou necessidades operacionais. Se uma alteração ou encerramento planejado afetar significativamente os usuários, a Empresa avisará com antecedência por um comunicado no jogo ou na tela do serviço, na medida do possível.",
                    "Se o Serviço for encerrado, a Empresa informará como serão tratados conteúdos pagos e moedas restantes, conforme a lei aplicável e as políticas da loja correspondente.",
                ]),
                ("Artigo 6. Restrições e encerramento da conta", [
                    "Você pode solicitar o encerramento da conta nas configurações do jogo ou pelo e-mail komopirates@gmail.com. Após o pedido, aplica-se um período de carência de sete dias; depois dele, começa o processo de exclusão da conta, dos dados de progresso e dos registros de classificação. Se entrar novamente na mesma conta durante esse período, o pedido será cancelado. Após a exclusão, a conta e os dados do jogo não poderão ser recuperados. Informações cuja retenção seja exigida por lei e o mínimo necessário para segurança e prevenção de abusos poderão ser mantidos separadamente.",
                    "Se você violar estes Termos ou a lei aplicável, ou criar risco grave para a operação ou segurança do Serviço, a Empresa poderá, conforme a gravidade e a urgência, emitir advertência, limitar recursos, suspender a conta ou encerrar o contrato de uso. Quando possível, informará o motivo e como contestar a medida.",
                ]),
                ("Artigo 7. Propriedade intelectual", [
                    "Os direitos sobre o Serviço e seus códigos de jogo, telas, personagens, gráficos, músicas, textos e marcas pertencem à Empresa ou aos respectivos titulares legítimos. Você pode usar o Serviço e o conteúdo apenas na medida necessária para jogar pessoalmente. Não pode copiar, distribuir, modificar ou vender esse material sem autorização prévia do titular ou fora das hipóteses permitidas por lei.",
                ]),
                ("Artigo 8. Proteção de dados pessoais", [
                    "A Empresa trata dados pessoais conforme a Política de Privacidade e a lei aplicável. Você pode consultar a Política de Privacidade antes de usar o Serviço.",
                ]),
                ("Artigo 9. Responsabilidade e lei aplicável", [
                    "A Empresa se esforçará para fornecer o Serviço de forma estável na medida permitida pela lei aplicável. Estes Termos não limitam a responsabilidade por danos causados intencionalmente ou por negligência da Empresa nem os direitos garantidos por lei aos consumidores.",
                    "Estes Termos serão interpretados conforme as leis da República da Coreia. Disputas relacionadas ao Serviço serão resolvidas perante a autoridade ou o tribunal competente, nos termos da lei aplicável.",
                ]),
                ("Artigo 10. Empresa e contato", [
                    "Empresa: Komopirates (코모파이러츠)",
                    "Endereço: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, República da Coreia",
                    "Contato: komopirates@gmail.com",
                ]),
            ],
        },
    },
}

# European Portuguese shares the complete Portuguese text, with spelling and
# common vocabulary adapted for Portugal while retaining the same legal scope.
def _european_portuguese(document: dict[str, object]) -> dict[str, object]:
    replacements = (
        ("aplicativos", "aplicações"),
        ("aplicativo", "aplicação"),
        ("Provedor", "Fornecedor"),
        ("provedor", "fornecedor"),
        ("usuários", "utilizadores"),
        ("usuário", "utilizador"),
        ("configurações", "definições"),
        ("celular", "telemóvel"),
        ("encerramento da conta", "eliminação da conta"),
    )
    converted = copy.deepcopy(document)
    for index, (heading, paragraphs) in enumerate(converted["sections"]):
        converted["sections"][index] = (
            heading,
            [
                reduce(lambda text, pair: text.replace(*pair), replacements, paragraph)
                for paragraph in paragraphs
            ],
        )
    return converted

EXTRA_DOCUMENTS["pt-PT"] = {
    kind: _european_portuguese(document)
    for kind, document in EXTRA_DOCUMENTS["pt-BR"].items()
}
EXTRA_DOCUMENTS["pt-PT"]["terms"]["title"] = "Termos de Utilização"
EXTRA_DOCUMENTS["pt-PT"]["terms"]["sections"][0] = (
    "Artigo 1. Finalidade e âmbito",
    EXTRA_DOCUMENTS["pt-PT"]["terms"]["sections"][0][1],
)

EXTRA_DOCUMENTS["ru"] = {
    "privacy": {
        "title": "Политика конфиденциальности",
        "intro": "Komopirates уважает вашу конфиденциальность и соблюдает применимые законы о защите персональных данных. В этой Политике объясняется, какие персональные данные обрабатываются в мобильных играх и сетевых функциях Komopirates, а также на этом сайте с юридическими документами, для каких целей и в течение какого срока, и какие права есть у пользователей. Политика описывает сервис, планируемый к выпуску в магазинах приложений. Текущая внутренняя тестовая версия работает в среде разработки и использует тестовые настройки рекламы, поэтому некоторые функции и сроки хранения могут отличаться от версии для выпуска.",
        "sections": [
            ("1. Оператор данных и контакты", [
                "Оператор персональных данных: Komopirates (코모파이러츠)",
                "Адрес: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Республика Корея",
                "Вопросы о конфиденциальности и запросы об осуществлении прав: komopirates@gmail.com",
            ]),
            ("2. Обрабатываемые персональные данные и цели", [
                "Мы обрабатываем идентификатор гостевой учетной записи и идентификатор игрока на сервере, чтобы определить учетную запись и подтвердить использование игры. Выбранные вами отображаемое имя и значок профиля, язык и регион, а также игровые данные — прохождение обучения и уровней, герои, руны, навыки, имеющаяся игровая валюта и предметы, история получения наград и записи рейтингов — используются для сохранения и восстановления игрового состояния, а также для работы профиля и рейтинга.",
                "Для предоставления сервиса, проверки совместимости, диагностики ошибок, обеспечения безопасности и предотвращения злоупотреблений мы используем платформу приложения (iOS или Android), версию и сборку приложения, модель устройства, переданный приложением код страны или региона, время доступа и сетевую информацию, необходимую для запросов к сервису. Сервер может использовать IP-адрес запроса для определения кода страны; сам механизм определения страны не сохраняет IP-адрес.",
                "Когда доступны вознаграждаемые объявления, запросы и воспроизведение рекламы обрабатываются Google Mobile Ads SDK. SDK может автоматически собирать и передавать IP-адрес, взаимодействия с рекламой в приложении (например, запуск приложения, касания экрана и просмотры рекламы), диагностические сведения и идентификаторы устройства или учетной записи, такие как рекламный идентификатор и App Set ID. Google может использовать эти сведения для показа рекламы, оценки эффективности рекламы и приложения, аналитики и предотвращения злоупотреблений. Рекламные награды записываются в игровые данные прогресса.",
                "Если вы обращаетесь к нам, мы используем предоставленные адрес электронной почты и сообщение, чтобы ответить и обработать запрос. Не отправляйте конфиденциальные сведения или персональные данные другого лица, если в этом нет необходимости.",
                "Если в версии для выпуска появятся сторонний вход в учетную запись, платежи или другая сторонняя функция, до ее предоставления мы обновим эту Политику и укажем соответствующие данные, цели, поставщиков и сроки хранения. При наличии платежей Apple App Store или Google Play обрабатывает платежные данные; Komopirates обрабатывает только идентификаторы транзакций, необходимые для проверки платежа и выдачи приобретенного предмета.",
            ]),
            ("3. Поставщики услуг и трансграничная обработка", [
                "Игровые учетные записи и игровые данные обрабатываются на серверах, работающих с использованием Amazon Web Services (AWS), включая Cognito, API Gateway, Lambda и DynamoDB. Основной регион хранения данных игры — Сеул, Республика Корея (ap-northeast-2). AWS обрабатывает данные как поставщик инфраструктуры в объеме, необходимом для работы сервиса.",
                "Рекламные данные, передаваемые через Google Mobile Ads SDK, поступают в рекламные сервисы Google. Запросы рекламы передаются через Интернет с использованием шифрования. Google может обрабатывать связанную информацию в США и других странах, где работают его сервисы. Передаются рекламные сведения, описанные в разделе 2, для показа и оценки рекламы, аналитики и предотвращения злоупотреблений. Обработка происходит при запросе рекламы; сроки хранения и удаление определяются политиками и настройками Google. Подробнее: https://policies.google.com/privacy.",
                "На этом сайте юридических документов нет отдельной учетной записи, формы обратной связи, рекламы, аналитических инструментов или файлов cookie. Для доставки страницы AWS CloudFront может обрабатывать IP-адрес, время запроса, запрошенный путь и сведения о браузере. Стандартное хранение журналов доступа для этого сайта не включено.",
            ]),
            ("4. Сроки хранения и удаление", [
                "Данные учетной записи, профиля и игрового прогресса хранятся, пока учетная запись активна. После запроса на удаление учетной записи действует семидневный льготный период. Вход в ту же учетную запись в течение этого периода отменяет запрос. По истечении семи дней начинается удаление учетной записи, данных игрового прогресса и рейтинговых записей.",
                "Для защиты сервиса и предотвращения повторной привязки удаленной учетной записи минимальный объем идентификационных сведений может храниться отдельно. Мы используем их только в необходимом объеме для предотвращения восстановления или повторной регистрации учетной записи либо злоупотреблений и удаляем после достижения этой цели. Данные, которые требуется хранить по закону, хранятся отдельно в течение установленного законом срока.",
                "Журналы работы сервера собираются для расследования ошибок и проблем безопасности и, согласно текущей настройке игрового сервера, автоматически удаляются не позднее чем через 14 дней. Обращения по электронной почте удаляются после срока, необходимого для ответа и урегулирования связанных споров, если закон не требует более длительного хранения.",
                "По истечении срока хранения или когда данные больше не нужны для цели обработки мы без промедления уничтожаем их способом, исключающим восстановление. Данные, подлежащие хранению по закону, хранятся и обрабатываются отдельно от остальных персональных данных.",
            ]),
            ("5. Права пользователей и законных представителей", [
                "Вы можете запросить доступ к своим персональным данным, их исправление или удаление либо ограничение обработки. Удаление учетной записи можно запросить в игре или по адресу komopirates@gmail.com. Мы можем запросить минимальный объем сведений, необходимый для подтверждения личности, и ответим в соответствии с процедурами и сроками применимого законодательства.",
                "Если для обработки персональных данных ребенка младше 14 лет требуется согласие, мы получаем и проверяем согласие его законного представителя. Законный представитель может от имени ребенка реализовать права на доступ, исправление, удаление и ограничение обработки. Возрастная маркировка магазина «для всех возрастов» не заменяет согласие законного представителя на обработку персональных данных.",
            ]),
            ("6. Меры безопасности", [
                "Komopirates ограничивает права доступа необходимым объемом, шифрует связь с серверами и применяет шифрование и контроль доступа к облачным хранилищам данных. Ответственные сотрудники управляют доступом к персональным данным и настройкам сервиса и проводят необходимые проверки для предотвращения инцидентов безопасности.",
            ]),
            ("7. Изменения Политики", [
                "При изменении законодательства, сервиса или наших практик обработки данных мы опубликуем обновленную Политику на этом сайте. О существенных изменениях пользователей также уведомят разумным способом, например объявлением в игре.",
            ]),
        ],
    },
    "terms": {
        "title": "Условия использования",
        "intro": "Эти Условия устанавливают правила использования мобильных игр и связанных сетевых функций Komopirates, а также права, обязанности и ответственность пользователей и Komopirates. Они описывают сервис, планируемый к выпуску в магазинах приложений; для внутренних тестовых версий могут действовать отдельные тестовые уведомления.",
        "sections": [
            ("Статья 1. Цель и область применения", [
                "Эти Условия применяются к использованию мобильных игр и связанных онлайн-сервисов («Сервис»), предоставляемых Komopirates (코모파이러츠, «Компания»).",
                "До установки или использования Сервиса ознакомьтесь с этими Условиями и Политикой конфиденциальности. Продолжение использования Сервиса означает согласие с Условиями в пределах, разрешенных применимым законодательством. Если на отдельном экране запрашивается принятие Условий, для использования Сервиса необходимо завершить этот шаг.",
            ]),
            ("Статья 2. Право на использование и учетные записи", [
                "Возрастной рейтинг Сервиса в магазинах приложений — «для всех возрастов» (3+). Этот рейтинг классифицирует содержимое магазина и не определяет дееспособность пользователя и не заменяет требуемое согласие законного представителя на обработку персональных данных. Несовершеннолетние должны получить согласие законного представителя, предусмотренное применимым законодательством, до использования Сервиса.",
                "Сервис может использовать гостевую учетную запись для идентификации пользователя и сохранения игровых данных. Поскольку идентификаторы гостевой учетной записи могут храниться на устройстве, удаление приложения, сброс устройства или его замена могут сделать учетную запись или прогресс невосстановимыми. Если предлагается функция привязки учетной записи для восстановления, следуйте инструкциям этой функции.",
                "Вы отвечаете за управление своей учетной записью и устройством. Нельзя передавать учетную запись другому лицу или использовать ее ненадлежащим образом.",
            ]),
            ("Статья 3. Сервис и игровой контент", [
                "Сервис включает функции, описанные в игре: игровой процесс, сохранение учетной записи и прогресса, отображение профилей и рейтингов, рекламу с вознаграждением и награды за просмотр рекламы. Доступные функции могут различаться в зависимости от устройства, операционной системы, региона и состояния сервиса.",
                "Игровая валюта, предметы, герои, руны, навыки и иной цифровой контент предоставляются для использования в Сервисе. Если не указано иное, они не имеют денежной стоимости, не обмениваются на деньги, не переносятся на другую учетную запись и не продаются. Если предлагается платный контент, его цена, условия предоставления и порядок возврата или отмены указываются на экране покупки и в соответствии с правилами соответствующего магазина с соблюдением прав, предоставленных законом.",
                "После подтверждения возврата средств за купленные самоцветы самоцветы, начисленные за эту покупку, списываются с учетной записи. Если самоцветы уже потрачены и остатка недостаточно, баланс самоцветов может стать отрицательным. Возврат средств и списание самоцветов регулируются применимым законодательством и правилами соответствующего магазина.",
                "Награды за просмотр рекламы зависят от ответа поставщика рекламы и проверки Сервисом. Если реклама не воспроизводится или награда не начислена, обратитесь по адресу komopirates@gmail.com.",
            ]),
            ("Статья 4. Обязанности пользователя", [
                "Вы обязаны соблюдать применимое законодательство, эти Условия и уведомления в игре. Запрещается нарушать права или конфиденциальность других лиц; использовать читы, измененное программное обеспечение или автоматизацию; злоупотреблять учетными записями, рейтингами, наградами или платежными системами; мешать работе серверов или доступу других пользователей к Сервису.",
                "Не указывайте в имени профиля и других данных, видимых другим пользователям, персональные данные — например, контакты или адрес, позволяющие установить вашу личность или личность другого человека. При подтверждении нарушения Компания может принять необходимые меры для защиты Сервиса.",
            ]),
            ("Статья 5. Изменение и приостановка Сервиса", [
                "Компания может изменить или временно приостановить весь Сервис или его часть в связи с обновлениями, техническим обслуживанием, мерами безопасности, устранением сбоев, проблемами связи или платформы либо эксплуатационной необходимостью. Если планируемое изменение или прекращение Сервиса существенно затрагивает пользователей, Компания по возможности заранее сообщит об этом в игре или на экране Сервиса.",
                "При прекращении Сервиса Компания сообщит, как будут обработаны платный контент и остаток валюты, в соответствии с применимым законодательством и правилами соответствующего магазина.",
            ]),
            ("Статья 6. Ограничение учетной записи и удаление", [
                "Запросить удаление учетной записи можно в настройках игры или по адресу komopirates@gmail.com. После запроса действует семидневный льготный период; затем начинается удаление учетной записи, данных игрового прогресса и рейтинговых записей. Вход в ту же учетную запись в течение этого периода отменяет запрос. После завершения удаления учетную запись и игровые данные восстановить нельзя. Отдельно могут храниться сведения, которые необходимо сохранять по закону, и минимальные данные, необходимые для безопасности и предотвращения злоупотреблений.",
                "Если вы нарушаете эти Условия или применимое законодательство либо создаете серьезный риск для работы или безопасности Сервиса, Компания с учетом тяжести и срочности может вынести предупреждение, ограничить функции, заблокировать учетную запись или расторгнуть договор использования. По возможности Компания укажет причину и порядок подачи возражения.",
            ]),
            ("Статья 7. Интеллектуальная собственность", [
                "Права на Сервис и его игровой код, экраны, персонажей, графику, музыку, тексты и товарные знаки принадлежат Компании или соответствующим правообладателям. Сервис и его содержимое можно использовать только в объеме, необходимом для личной игры. Запрещается копировать, распространять, изменять или продавать их без предварительного разрешения правообладателя, кроме случаев, разрешенных законом.",
            ]),
            ("Статья 8. Защита персональных данных", [
                "Компания обрабатывает персональные данные в соответствии с Политикой конфиденциальности и применимым законодательством. Перед использованием Сервиса вы можете ознакомиться с Политикой конфиденциальности.",
            ]),
            ("Статья 9. Ответственность и применимое право", [
                "Компания стремится обеспечивать стабильную работу Сервиса в пределах, разрешенных применимым законодательством. Эти Условия не ограничивают ответственность за ущерб, причиненный умышленно или по неосторожности Компании, и предусмотренные законом права потребителей.",
                "Эти Условия толкуются в соответствии с законодательством Республики Корея. Споры, связанные с Сервисом, разрешаются компетентным органом или судом в соответствии с применимым законодательством.",
            ]),
            ("Статья 10. Компания и контакты", [
                "Компания: Komopirates (코모파이러츠)",
                "Адрес: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Республика Корея",
                "Контакт: komopirates@gmail.com",
            ]),
        ],
    },
}

EXTRA_DOCUMENTS["th"] = {
    "privacy": {
        "title": "นโยบายความเป็นส่วนตัว",
        "intro": "Komopirates เคารพความเป็นส่วนตัวของคุณและปฏิบัติตามกฎหมายคุ้มครองข้อมูลที่เกี่ยวข้อง นโยบายนี้อธิบายข้อมูลส่วนบุคคลที่ประมวลผลผ่านเกมมือถือและฟีเจอร์ออนไลน์ของ Komopirates รวมถึงเว็บไซต์เอกสารทางกฎหมายนี้ วัตถุประสงค์และระยะเวลาการเก็บรักษา ตลอดจนสิทธิของคุณ เนื้อหานี้อธิบายบริการที่วางแผนไว้สำหรับการเปิดให้บริการผ่านสโตร์ เวอร์ชันทดสอบภายในปัจจุบันใช้สภาพแวดล้อมสำหรับพัฒนาและการตั้งค่าโฆษณาทดสอบ ดังนั้นฟีเจอร์และแนวปฏิบัติในการเก็บรักษาบางอย่างอาจแตกต่างจากเวอร์ชันที่จะเปิดให้บริการจริง",
        "sections": [
            ("1. ผู้ควบคุมข้อมูลและช่องทางติดต่อ", [
                "ผู้ควบคุมข้อมูลส่วนบุคคล: Komopirates (코모파이러츠)",
                "ที่อยู่: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, สาธารณรัฐเกาหลี",
                "คำถามเกี่ยวกับความเป็นส่วนตัวและคำขอใช้สิทธิ: komopirates@gmail.com",
            ]),
            ("2. ข้อมูลส่วนบุคคลที่ประมวลผลและวัตถุประสงค์", [
                "เราประมวลผลตัวระบุบัญชีผู้เล่นแบบผู้เยี่ยมชมและรหัสผู้เล่นบนเซิร์ฟเวอร์เพื่อระบุบัญชีและยืนยันการใช้เกม ชื่อที่แสดงและไอคอนโปรไฟล์ที่คุณเลือก ภาษาและภูมิภาค รวมถึงข้อมูลเกม เช่น ความคืบหน้าของบทสอนและด่าน ฮีโร่ รูน ทักษะ เงินและไอเท็มที่มี ประวัติการรับรางวัล และสถิติอันดับ จะใช้เพื่อบันทึกและกู้คืนสถานะเกม รวมถึงให้บริการโปรไฟล์และอันดับ",
                "เราใช้แพลตฟอร์มของแอป (iOS หรือ Android) เวอร์ชันและบิลด์ของแอป รุ่นอุปกรณ์ รหัสประเทศหรือภูมิภาคที่แอปส่งมา เวลาเข้าใช้ และข้อมูลเครือข่ายที่จำเป็นต่อคำขอบริการ เพื่อให้บริการ ตรวจสอบความเข้ากันได้ วิเคราะห์ข้อผิดพลาด รักษาความปลอดภัย และป้องกันการใช้งานในทางที่ผิด เซิร์ฟเวอร์อาจใช้ที่อยู่ IP ของคำขอเพื่อคำนวณรหัสประเทศ แต่โค้ดค้นหาประเทศจะไม่จัดเก็บที่อยู่ IP เอง",
                "เมื่อมีโฆษณาที่ให้รางวัล Google Mobile Ads SDK จะจัดการคำขอและการแสดงโฆษณา SDK อาจเก็บรวบรวมและส่งที่อยู่ IP การโต้ตอบกับโฆษณาในแอป (เช่น การเปิดแอป การแตะหน้าจอ และการดูโฆษณา) ข้อมูลวินิจฉัย และตัวระบุอุปกรณ์หรือบัญชี เช่น Advertising ID และ App Set ID โดยอัตโนมัติ Google อาจใช้ข้อมูลนี้เพื่อแสดงโฆษณา วัดประสิทธิภาพโฆษณาและแอป วิเคราะห์ข้อมูล และป้องกันการใช้งานในทางที่ผิด เราบันทึกรางวัลจากโฆษณาไว้ในข้อมูลความคืบหน้าของเกม",
                "หากคุณติดต่อเรา เราจะใช้ที่อยู่อีเมลและข้อความที่คุณส่งเพื่อให้คำตอบและจัดการคำขอ โปรดอย่าส่งข้อมูลอ่อนไหวหรือข้อมูลส่วนบุคคลของผู้อื่น เว้นแต่จำเป็น",
                "หากบริการเวอร์ชันที่จะเปิดให้บริการเพิ่มการเข้าสู่ระบบผ่านบุคคลที่สาม การชำระเงิน หรือฟีเจอร์บุคคลที่สามอื่น เราจะปรับปรุงนโยบายนี้ก่อนเปิดให้ใช้ โดยระบุข้อมูล วัตถุประสงค์ ผู้ให้บริการ และระยะเวลาเก็บรักษาที่เกี่ยวข้อง หากมีการชำระเงิน Apple App Store หรือ Google Play จะประมวลผลข้อมูลการชำระเงิน ส่วน Komopirates จะประมวลผลเฉพาะรหัสธุรกรรมที่จำเป็นต่อการตรวจสอบการชำระเงินและมอบไอเท็มที่ซื้อ",
            ]),
            ("3. ผู้ให้บริการและการประมวลผลระหว่างประเทศ", [
                "บัญชีเกมและข้อมูลเกมประมวลผลบนเซิร์ฟเวอร์ที่ดำเนินงานด้วย Amazon Web Services (AWS) รวมถึง Cognito, API Gateway, Lambda และ DynamoDB ภูมิภาคจัดเก็บข้อมูลหลักของเกมคือกรุงโซล สาธารณรัฐเกาหลี (ap-northeast-2) AWS ประมวลผลข้อมูลในฐานะผู้ให้บริการโครงสร้างพื้นฐานเท่าที่จำเป็นต่อการให้บริการ",
                "ข้อมูลโฆษณาที่ส่งผ่าน Google Mobile Ads SDK จะถูกส่งต่อไปยังบริการโฆษณาของ Google คำขอโฆษณาส่งผ่านอินเทอร์เน็ตโดยใช้การเข้ารหัส Google อาจประมวลผลข้อมูลที่เกี่ยวข้องในสหรัฐอเมริกาและประเทศอื่นที่ให้บริการ ข้อมูลที่ส่งต่อคือข้อมูลโฆษณาตามที่อธิบายในข้อ 2 เพื่อแสดงและวัดผลโฆษณา วิเคราะห์ข้อมูล และป้องกันการใช้งานในทางที่ผิด การประมวลผลเกิดขึ้นเมื่อมีคำขอโฆษณา ส่วนระยะเวลาเก็บและวิธีลบเป็นไปตามนโยบายและการตั้งค่าของ Google ดูข้อมูลเพิ่มเติม: https://policies.google.com/privacy",
                "เว็บไซต์เอกสารทางกฎหมายนี้ไม่มีบัญชีแยกต่างหาก แบบฟอร์มติดต่อ โฆษณา เครื่องมือวิเคราะห์ หรือคุกกี้ เพื่อส่งหน้าเว็บ AWS CloudFront อาจประมวลผลที่อยู่ IP เวลาที่ร้องขอ เส้นทางที่ร้องขอ และข้อมูลเบราว์เซอร์ เว็บไซต์นี้ไม่ได้เปิดใช้การจัดเก็บบันทึกการเข้าถึงมาตรฐาน",
            ]),
            ("4. ระยะเวลาเก็บรักษาและการลบ", [
                "เราเก็บข้อมูลบัญชี โปรไฟล์ และความคืบหน้าของเกมตราบเท่าที่บัญชียังใช้งานอยู่ หลังจากขอลบบัญชีจะมีระยะเวลาผ่อนผัน 7 วัน หากเข้าสู่ระบบบัญชีเดิมในช่วงนี้ คำขอจะถูกยกเลิก เมื่อครบ 7 วันจะเริ่มขั้นตอนลบบัญชี ข้อมูลความคืบหน้าของเกม และบันทึกอันดับ",
                "เราอาจแยกเก็บข้อมูลระบุตัวตนขั้นต่ำเพื่อรักษาความปลอดภัยของบริการและป้องกันการเชื่อมบัญชีที่ลบไปแล้วกลับมาอีก เราใช้ข้อมูลนี้เท่าที่จำเป็นเพื่อป้องกันการกู้คืนบัญชี การสมัครใหม่ หรือการใช้งานในทางที่ผิด และลบเมื่อหมดวัตถุประสงค์ ข้อมูลที่กฎหมายกำหนดให้เก็บจะจัดเก็บแยกจากข้อมูลอื่นตามระยะเวลาที่กฎหมายกำหนด",
                "เราเก็บบันทึกการทำงานของเซิร์ฟเวอร์เพื่อตรวจสอบข้อผิดพลาดและปัญหาความปลอดภัย และตามการตั้งค่าเซิร์ฟเวอร์เกมปัจจุบัน บันทึกเหล่านี้จะถูกลบโดยอัตโนมัติภายในไม่เกิน 14 วัน เราลบอีเมลสอบถามหลังพ้นระยะเวลาที่จำเป็นต่อการตอบและจัดการข้อพิพาทที่เกี่ยวข้อง เว้นแต่กฎหมายกำหนดให้เก็บนานกว่านั้น",
                "เมื่อครบระยะเวลาเก็บรักษาหรือข้อมูลไม่จำเป็นต่อวัตถุประสงค์แล้ว เราจะทำลายข้อมูลโดยไม่ชักช้าด้วยวิธีที่ไม่สามารถกู้คืนได้ ข้อมูลที่ต้องเก็บตามกฎหมายจะจัดเก็บและดูแลแยกจากข้อมูลส่วนบุคคลอื่น",
            ]),
            ("5. สิทธิของผู้ใช้และผู้แทนโดยชอบธรรม", [
                "คุณขอเข้าถึง แก้ไข หรือลบข้อมูลส่วนบุคคล หรือขอจำกัดการประมวลผลได้ คุณสามารถขอลบบัญชีในเกมหรือส่งคำขอไปที่ komopirates@gmail.com เราอาจขอข้อมูลขั้นต่ำที่จำเป็นเพื่อยืนยันตัวตน และจะตอบกลับตามขั้นตอนและระยะเวลาที่กฎหมายที่เกี่ยวข้องกำหนด",
                "เมื่อจำเป็นต้องได้รับความยินยอมเพื่อประมวลผลข้อมูลส่วนบุคคลของเด็กอายุต่ำกว่า 14 ปี เราจะขอและตรวจสอบความยินยอมจากผู้แทนโดยชอบธรรม ผู้แทนโดยชอบธรรมใช้สิทธิขอเข้าถึง แก้ไข ลบ และจำกัดการประมวลผลแทนเด็กได้ การจัดระดับเกมว่าเหมาะกับทุกวัยในสโตร์ไม่ได้ใช้แทนความยินยอมของผู้แทนโดยชอบธรรมสำหรับการประมวลผลข้อมูลส่วนบุคคล",
            ]),
            ("6. มาตรการรักษาความปลอดภัย", [
                "Komopirates จำกัดสิทธิ์การเข้าถึงเท่าที่จำเป็น เข้ารหัสการสื่อสารกับเซิร์ฟเวอร์ และใช้การเข้ารหัสกับการควบคุมการเข้าถึงในพื้นที่เก็บข้อมูลบนคลาวด์ ผู้รับผิดชอบดูแลการเข้าถึงข้อมูลส่วนบุคคลและการตั้งค่าบริการ และตรวจสอบตามความจำเป็นเพื่อป้องกันเหตุการณ์ด้านความปลอดภัย",
            ]),
            ("7. การเปลี่ยนแปลงนโยบายนี้", [
                "หากกฎหมาย บริการ หรือแนวปฏิบัติการประมวลผลข้อมูลของเราเปลี่ยนแปลง เราจะเผยแพร่นโยบายฉบับแก้ไขบนเว็บไซต์นี้ และจะแจ้งการเปลี่ยนแปลงสำคัญแก่ผู้ใช้ด้วยวิธีที่เหมาะสม เช่น ประกาศภายในเกม",
            ]),
        ],
    },
    "terms": {
        "title": "ข้อกำหนดการให้บริการ",
        "intro": "ข้อกำหนดนี้กำหนดเงื่อนไขการใช้เกมมือถือและฟีเจอร์ออนไลน์ที่เกี่ยวข้องซึ่ง Komopirates ให้บริการ รวมถึงสิทธิ หน้าที่ และความรับผิดชอบของผู้ใช้และ Komopirates เนื้อหานี้อธิบายบริการที่วางแผนไว้สำหรับการเปิดให้บริการผ่านสโตร์ เวอร์ชันทดสอบภายในอาจอยู่ภายใต้ประกาศการทดสอบแยกต่างหาก",
        "sections": [
            ("ข้อ 1 วัตถุประสงค์และขอบเขต", [
                "ข้อกำหนดนี้ใช้กับการใช้เกมมือถือและบริการออนไลน์ที่เกี่ยวข้อง (เรียกว่า “บริการ”) ซึ่งให้บริการโดย Komopirates (코모파이러츠 เรียกว่า “บริษัท”)",
                "โปรดอ่านข้อกำหนดนี้และนโยบายความเป็นส่วนตัวก่อนติดตั้งหรือใช้บริการ หากคุณใช้บริการต่อ จะถือว่าคุณยอมรับข้อกำหนดนี้เท่าที่กฎหมายที่เกี่ยวข้องอนุญาต หากหน้าจอใดขอให้ยอมรับข้อกำหนดแยกต่างหาก คุณต้องดำเนินการยอมรับให้เสร็จก่อนจึงจะใช้บริการได้",
            ]),
            ("ข้อ 2 คุณสมบัติและบัญชีผู้ใช้", [
                "การจัดระดับอายุของบริการในสโตร์คือเหมาะกับทุกวัย (3+) การจัดระดับนี้เป็นการจำแนกเนื้อหาในสโตร์ ไม่ได้กำหนดความสามารถตามกฎหมายของผู้ใช้ และไม่ใช้แทนความยินยอมจากผู้แทนโดยชอบธรรมที่อาจจำเป็นต่อการประมวลผลข้อมูลส่วนบุคคล ผู้เยาว์ต้องได้รับความยินยอมจากผู้แทนโดยชอบธรรมตามที่กฎหมายกำหนดก่อนใช้บริการ",
                "บริการอาจใช้บัญชีผู้เยี่ยมชมเพื่อระบุตัวคุณและบันทึกข้อมูลเกม เนื่องจากตัวระบุบัญชีผู้เยี่ยมชมอาจเก็บไว้ในอุปกรณ์ การลบแอป การรีเซ็ตอุปกรณ์ หรือเปลี่ยนอุปกรณ์อาจทำให้ไม่สามารถกู้คืนบัญชีหรือความคืบหน้าได้ หากมีฟีเจอร์เชื่อมบัญชีเพื่อกู้คืน ให้ทำตามคำแนะนำของฟีเจอร์นั้น",
                "คุณมีหน้าที่จัดการบัญชีและอุปกรณ์ของตนเอง ห้ามแบ่งปันบัญชีกับผู้อื่นหรือใช้บัญชีในทางที่ไม่เหมาะสม",
            ]),
            ("ข้อ 3 บริการและเนื้อหาเกม", [
                "บริการประกอบด้วยฟีเจอร์ที่ระบุไว้ในเกม เช่น การเล่นเกม การบันทึกบัญชีและความคืบหน้า การแสดงโปรไฟล์และอันดับ โฆษณาที่ให้รางวัล และรางวัลจากการดูโฆษณา ฟีเจอร์ที่ใช้ได้อาจแตกต่างตามอุปกรณ์ ระบบปฏิบัติการ ภูมิภาค และสถานะของบริการ",
                "เงินในเกม ไอเท็ม ฮีโร่ รูน ทักษะ และเนื้อหาดิจิทัลอื่นมีไว้ใช้ในบริการ เว้นแต่ระบุไว้เป็นอย่างอื่น สิ่งเหล่านี้ไม่มีมูลค่าเป็นเงินสด แลกเป็นเงินสด โอนไปบัญชีอื่น หรือขายไม่ได้ หากมีเนื้อหาที่ต้องชำระเงิน ราคาซื้อ เงื่อนไขการส่งมอบ และวิธีคืนเงินหรือยกเลิกจะแสดงบนหน้าซื้อและเป็นไปตามนโยบายของสโตร์ที่เกี่ยวข้อง โดยคำนึงถึงสิทธิที่กฎหมายรับรองแก่ผู้ใช้",
                "เมื่อการคืนเงินสำหรับเจมที่ซื้อได้รับการยืนยัน เจมที่ได้รับจากการซื้อนั้นจะถูกหักออกจากบัญชี หากใช้เจมไปแล้วและยอดคงเหลือไม่เพียงพอ ยอดเจมอาจติดลบได้ การคืนเงินและการหักเจมเป็นไปตามกฎหมายที่ใช้บังคับและนโยบายของร้านค้าที่เกี่ยวข้อง",
                "รางวัลจากการดูโฆษณาขึ้นอยู่กับการตอบกลับของผู้ให้บริการโฆษณาและการตรวจสอบของบริการ หากโฆษณาเล่นไม่ได้หรือไม่ได้รับรางวัล โปรดติดต่อ komopirates@gmail.com",
            ]),
            ("ข้อ 4 หน้าที่ของผู้ใช้", [
                "คุณต้องปฏิบัติตามกฎหมายที่เกี่ยวข้อง ข้อกำหนดนี้ และประกาศในเกม ห้ามละเมิดสิทธิหรือความเป็นส่วนตัวของผู้อื่น ใช้โปรแกรมโกง ซอฟต์แวร์ดัดแปลง หรือระบบอัตโนมัติ แสวงหาประโยชน์จากบัญชี อันดับ รางวัล หรือระบบชำระเงิน หรือรบกวนเซิร์ฟเวอร์และการเข้าถึงบริการของผู้ใช้อื่น",
                "อย่าใส่ข้อมูลส่วนบุคคล เช่น ข้อมูลติดต่อหรือที่อยู่ที่ระบุตัวคุณหรือผู้อื่นได้ ไว้ในชื่อโปรไฟล์หรือข้อมูลอื่นที่ผู้ใช้อื่นมองเห็น หากบริษัทตรวจพบการละเมิด บริษัทอาจดำเนินมาตรการที่จำเป็นเพื่อปกป้องบริการ",
            ]),
            ("ข้อ 5 การเปลี่ยนแปลงและการระงับบริการ", [
                "บริษัทอาจเปลี่ยนแปลงหรือระงับบริการทั้งหมดหรือบางส่วนชั่วคราวเพื่ออัปเดต บำรุงรักษา รักษาความปลอดภัย แก้ไขเหตุขัดข้อง แก้ปัญหาการสื่อสารหรือแพลตฟอร์ม หรือเพื่อตอบสนองความจำเป็นในการดำเนินงาน หากการเปลี่ยนแปลงหรือยุติบริการที่วางแผนไว้ส่งผลสำคัญต่อผู้ใช้ บริษัทจะแจ้งล่วงหน้าผ่านประกาศในเกมหรือหน้าบริการเท่าที่ทำได้",
                "หากยุติบริการ บริษัทจะแจ้งวิธีจัดการเนื้อหาที่ชำระเงินและเงินคงเหลือตามกฎหมายที่เกี่ยวข้องและนโยบายของสโตร์นั้น",
            ]),
            ("ข้อ 6 การจำกัดบัญชีและการยกเลิกบัญชี", [
                "คุณขอยกเลิกบัญชีได้จากการตั้งค่าในเกมหรือส่งอีเมลไปที่ komopirates@gmail.com หลังส่งคำขอจะมีระยะเวลาผ่อนผัน 7 วัน เมื่อครบกำหนดจะเริ่มขั้นตอนลบบัญชี ข้อมูลความคืบหน้า และบันทึกอันดับ หากเข้าสู่ระบบบัญชีเดิมในช่วงดังกล่าว คำขอจะถูกยกเลิก เมื่อลบเสร็จแล้วจะกู้คืนบัญชีและข้อมูลเกมไม่ได้ ข้อมูลที่กฎหมายกำหนดให้เก็บและข้อมูลขั้นต่ำที่จำเป็นต่อความปลอดภัยและการป้องกันการใช้งานในทางที่ผิดอาจถูกเก็บแยกไว้",
                "หากคุณละเมิดข้อกำหนดนี้หรือกฎหมายที่เกี่ยวข้อง หรือสร้างความเสี่ยงร้ายแรงต่อการดำเนินงานหรือความปลอดภัยของบริการ บริษัทอาจเตือน จำกัดฟีเจอร์ ระงับบัญชี หรือยกเลิกสัญญาการใช้บริการตามระดับความร้ายแรงและความเร่งด่วน หากทำได้ บริษัทจะแจ้งเหตุผลและวิธีอุทธรณ์",
            ]),
            ("ข้อ 7 ทรัพย์สินทางปัญญา", [
                "สิทธิในบริการและโค้ดเกม หน้าจอ ตัวละคร ภาพกราฟิก เพลง ข้อความ และเครื่องหมายการค้าเป็นของบริษัทหรือเจ้าของสิทธิที่ถูกต้อง คุณใช้บริการและเนื้อหาได้เท่าที่จำเป็นสำหรับการเล่นเกมส่วนตัวเท่านั้น ห้ามคัดลอก แจกจ่าย แก้ไข หรือขาย เว้นแต่เจ้าของสิทธิอนุญาตล่วงหน้าหรือกฎหมายอนุญาต",
            ]),
            ("ข้อ 8 การคุ้มครองข้อมูลส่วนบุคคล", [
                "บริษัทประมวลผลข้อมูลส่วนบุคคลตามนโยบายความเป็นส่วนตัวและกฎหมายที่เกี่ยวข้อง คุณสามารถอ่านนโยบายความเป็นส่วนตัวก่อนใช้บริการ",
            ]),
            ("ข้อ 9 ความรับผิดและกฎหมายที่ใช้บังคับ", [
                "บริษัทจะพยายามให้บริการอย่างมีเสถียรภาพเท่าที่กฎหมายที่เกี่ยวข้องอนุญาต ข้อกำหนดนี้ไม่จำกัดความรับผิดสำหรับความเสียหายที่เกิดจากการจงใจหรือประมาทเลินเล่อของบริษัท หรือสิทธิที่กฎหมายรับรองแก่ผู้บริโภค",
                "ข้อกำหนดนี้ตีความตามกฎหมายของสาธารณรัฐเกาหลี ข้อพิพาทเกี่ยวกับบริการจะได้รับการพิจารณาโดยหน่วยงานหรือศาลที่มีอำนาจตามกฎหมายที่เกี่ยวข้อง",
            ]),
            ("ข้อ 10 บริษัทและช่องทางติดต่อ", [
                "บริษัท: Komopirates (코모파이러츠)",
                "ที่อยู่: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, สาธารณรัฐเกาหลี",
                "ติดต่อ: komopirates@gmail.com",
            ]),
        ],
    },
}

EXTRA_DOCUMENTS["vi"] = {
    "privacy": {
        "title": "Chính sách quyền riêng tư",
        "intro": "Komopirates tôn trọng quyền riêng tư của bạn và tuân thủ các luật bảo vệ dữ liệu áp dụng. Chính sách này giải thích dữ liệu cá nhân được xử lý thông qua trò chơi di động và các tính năng trực tuyến của Komopirates, cũng như trang web tài liệu pháp lý này, mục đích và thời hạn lưu giữ dữ liệu, cùng các quyền của bạn. Nội dung mô tả dịch vụ dự kiến phát hành trên cửa hàng ứng dụng. Phiên bản thử nghiệm nội bộ hiện tại sử dụng môi trường phát triển và cài đặt quảng cáo thử nghiệm, vì vậy một số tính năng và cách lưu giữ có thể khác với phiên bản phát hành.",
        "sections": [
            ("1. Đơn vị kiểm soát dữ liệu và liên hệ", [
                "Đơn vị kiểm soát dữ liệu cá nhân: Komopirates (코모파이러츠)",
                "Địa chỉ: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Hàn Quốc",
                "Câu hỏi về quyền riêng tư và yêu cầu thực hiện quyền: komopirates@gmail.com",
            ]),
            ("2. Dữ liệu cá nhân được xử lý và mục đích", [
                "Chúng tôi xử lý mã nhận diện tài khoản khách và mã người chơi trên máy chủ để xác định tài khoản và xác thực việc sử dụng trò chơi. Tên hiển thị và biểu tượng hồ sơ bạn chọn, ngôn ngữ và khu vực, cùng dữ liệu trò chơi — gồm tiến độ hướng dẫn và màn chơi, anh hùng, rune, kỹ năng, tiền tệ và vật phẩm đang có, lịch sử nhận thưởng và hồ sơ xếp hạng — được dùng để lưu và khôi phục trạng thái trò chơi, đồng thời cung cấp tính năng hồ sơ và xếp hạng.",
                "Chúng tôi sử dụng nền tảng ứng dụng (iOS hoặc Android), phiên bản và bản dựng ứng dụng, kiểu thiết bị, mã quốc gia hoặc khu vực do ứng dụng gửi, thời điểm truy cập và thông tin mạng cần cho yêu cầu dịch vụ để cung cấp dịch vụ, kiểm tra khả năng tương thích, chẩn đoán lỗi, duy trì bảo mật và ngăn chặn lạm dụng. Máy chủ có thể dùng địa chỉ IP của yêu cầu để tính mã quốc gia; riêng chức năng tra cứu quốc gia không lưu địa chỉ IP.",
                "Khi có quảng cáo nhận thưởng, Google Mobile Ads SDK xử lý yêu cầu và việc phát quảng cáo. SDK có thể tự động thu thập và truyền địa chỉ IP, tương tác quảng cáo trong ứng dụng (chẳng hạn mở ứng dụng, chạm màn hình và xem quảng cáo), thông tin chẩn đoán và mã nhận diện thiết bị hoặc tài khoản như Advertising ID và App Set ID. Google có thể dùng thông tin này để phân phối quảng cáo, đo lường hiệu quả quảng cáo và ứng dụng, phân tích và ngăn chặn lạm dụng. Phần thưởng quảng cáo được ghi nhận trong dữ liệu tiến trình trò chơi.",
                "Nếu bạn liên hệ với chúng tôi, chúng tôi dùng địa chỉ email và nội dung bạn cung cấp để phản hồi và xử lý yêu cầu. Vui lòng không gửi thông tin nhạy cảm hoặc dữ liệu cá nhân của người khác trừ khi cần thiết.",
                "Nếu dịch vụ khi phát hành bổ sung đăng nhập qua bên thứ ba, thanh toán hoặc tính năng bên thứ ba khác, chúng tôi sẽ cập nhật Chính sách này trước khi cung cấp tính năng đó, nêu rõ dữ liệu, mục đích, nhà cung cấp và thời hạn lưu giữ liên quan. Nếu có tính năng thanh toán, Apple App Store hoặc Google Play xử lý thông tin thanh toán; Komopirates chỉ xử lý mã giao dịch cần thiết để xác minh thanh toán và cấp vật phẩm đã mua.",
            ]),
            ("3. Nhà cung cấp dịch vụ và xử lý dữ liệu quốc tế", [
                "Tài khoản và dữ liệu trò chơi được xử lý trên máy chủ vận hành bằng Amazon Web Services (AWS), bao gồm Cognito, API Gateway, Lambda và DynamoDB. Khu vực lưu trữ chính của máy chủ trò chơi là Seoul, Hàn Quốc (ap-northeast-2). AWS xử lý dữ liệu với tư cách nhà cung cấp hạ tầng trong phạm vi cần thiết để vận hành dịch vụ.",
                "Dữ liệu quảng cáo gửi qua Google Mobile Ads SDK được chuyển đến các dịch vụ quảng cáo của Google. Yêu cầu quảng cáo được truyền qua Internet bằng phương thức mã hóa. Google có thể xử lý thông tin liên quan tại Hoa Kỳ và các quốc gia khác nơi Google vận hành dịch vụ. Thông tin được chuyển là dữ liệu quảng cáo nêu tại mục 2, nhằm phân phối và đo lường quảng cáo, phân tích và ngăn chặn lạm dụng. Việc xử lý diễn ra khi có yêu cầu quảng cáo; thời hạn lưu giữ và cách xóa tuân theo chính sách và cài đặt của Google. Tìm hiểu thêm: https://policies.google.com/privacy.",
                "Trang web tài liệu pháp lý này không dùng tài khoản riêng, biểu mẫu liên hệ, quảng cáo, công cụ phân tích hoặc cookie. Để phân phối trang, AWS CloudFront có thể xử lý địa chỉ IP, thời điểm yêu cầu, đường dẫn được yêu cầu và thông tin trình duyệt. Tính năng lưu nhật ký truy cập tiêu chuẩn không được bật cho trang web này.",
            ]),
            ("4. Thời hạn lưu giữ và xóa dữ liệu", [
                "Chúng tôi lưu thông tin tài khoản, hồ sơ và tiến trình trò chơi khi tài khoản còn hoạt động. Sau khi yêu cầu xóa tài khoản, thời gian chờ 7 ngày sẽ được áp dụng. Nếu đăng nhập lại cùng tài khoản trong thời gian này, yêu cầu sẽ bị hủy. Sau 7 ngày, quy trình xóa tài khoản, dữ liệu tiến trình trò chơi và hồ sơ xếp hạng sẽ bắt đầu.",
                "Một lượng thông tin nhận diện tối thiểu có thể được lưu riêng để bảo vệ dịch vụ và ngăn liên kết lại tài khoản đã xóa. Chúng tôi chỉ sử dụng thông tin này khi cần để ngăn khôi phục hoặc đăng ký lại tài khoản, hoặc ngăn chặn lạm dụng; chúng tôi xóa thông tin khi mục đích đó kết thúc. Thông tin phải lưu theo luật được lưu riêng trong thời hạn luật định.",
                "Nhật ký vận hành máy chủ được thu thập để điều tra lỗi và sự cố bảo mật; theo cài đặt máy chủ trò chơi hiện tại, nhật ký tự động bị xóa trong tối đa 14 ngày. Yêu cầu qua email được xóa sau khoảng thời gian cần để xử lý và giải quyết tranh chấp liên quan, trừ khi luật yêu cầu lưu lâu hơn.",
                "Khi hết thời hạn lưu giữ hoặc dữ liệu không còn cần cho mục đích xử lý, chúng tôi sẽ nhanh chóng hủy dữ liệu theo cách không thể khôi phục. Thông tin phải lưu theo luật được lưu trữ và quản lý riêng với dữ liệu cá nhân khác.",
            ]),
            ("5. Quyền của người dùng và người đại diện hợp pháp", [
                "Bạn có thể yêu cầu truy cập, chỉnh sửa hoặc xóa dữ liệu cá nhân, hoặc hạn chế việc xử lý dữ liệu. Bạn có thể yêu cầu xóa tài khoản trong trò chơi hoặc gửi yêu cầu đến komopirates@gmail.com. Chúng tôi có thể yêu cầu lượng thông tin tối thiểu cần thiết để xác minh danh tính và sẽ phản hồi theo quy trình, thời hạn của luật áp dụng.",
                "Khi cần có sự đồng ý để xử lý dữ liệu cá nhân của trẻ dưới 14 tuổi, chúng tôi sẽ lấy và xác minh sự đồng ý của người đại diện hợp pháp. Người đại diện hợp pháp có thể thay mặt trẻ thực hiện quyền truy cập, chỉnh sửa, xóa và hạn chế xử lý. Xếp hạng “mọi lứa tuổi” trên cửa hàng không thay thế sự đồng ý của người đại diện hợp pháp đối với việc xử lý dữ liệu cá nhân.",
            ]),
            ("6. Biện pháp bảo mật", [
                "Komopirates giới hạn quyền truy cập trong phạm vi cần thiết, mã hóa kết nối với máy chủ và áp dụng mã hóa cùng biện pháp kiểm soát truy cập cho kho dữ liệu đám mây. Nhân sự phụ trách quản lý quyền truy cập dữ liệu cá nhân và cài đặt dịch vụ, đồng thời thực hiện các kiểm tra cần thiết để ngăn ngừa sự cố bảo mật.",
            ]),
            ("7. Thay đổi Chính sách này", [
                "Nếu luật, dịch vụ hoặc cách thức xử lý dữ liệu của chúng tôi thay đổi, chúng tôi sẽ đăng Chính sách đã sửa đổi trên trang này. Chúng tôi cũng sẽ thông báo những thay đổi quan trọng bằng phương thức hợp lý, chẳng hạn như thông báo trong trò chơi.",
            ]),
        ],
    },
    "terms": {
        "title": "Điều khoản dịch vụ",
        "intro": "Các Điều khoản này quy định điều kiện sử dụng trò chơi di động và tính năng trực tuyến liên quan do Komopirates cung cấp, cũng như quyền, nghĩa vụ và trách nhiệm của người dùng và Komopirates. Nội dung mô tả dịch vụ dự kiến phát hành trên cửa hàng ứng dụng; phiên bản thử nghiệm nội bộ có thể áp dụng thông báo thử nghiệm riêng.",
        "sections": [
            ("Điều 1. Mục đích và phạm vi", [
                "Các Điều khoản này áp dụng cho việc sử dụng trò chơi di động và dịch vụ trực tuyến liên quan (“Dịch vụ”) do Komopirates (코모파이러츠, “Công ty”) cung cấp.",
                "Trước khi cài đặt hoặc sử dụng Dịch vụ, hãy đọc các Điều khoản này và Chính sách quyền riêng tư. Nếu tiếp tục sử dụng Dịch vụ, bạn được xem là đã đồng ý với các Điều khoản trong phạm vi luật áp dụng cho phép. Nếu một màn hình yêu cầu chấp nhận riêng, bạn phải hoàn tất bước đó để sử dụng Dịch vụ.",
            ]),
            ("Điều 2. Điều kiện sử dụng và tài khoản", [
                "Xếp hạng độ tuổi của Dịch vụ trên cửa hàng là phù hợp với mọi lứa tuổi (3+). Xếp hạng này phân loại nội dung trên cửa hàng, không quyết định năng lực pháp lý của người dùng và không thay thế sự đồng ý của người đại diện hợp pháp có thể được yêu cầu khi xử lý dữ liệu cá nhân. Người chưa thành niên phải có sự đồng ý của người đại diện hợp pháp theo luật áp dụng trước khi sử dụng Dịch vụ.",
                "Dịch vụ có thể dùng tài khoản khách để nhận diện bạn và lưu dữ liệu trò chơi. Vì mã nhận diện tài khoản khách có thể được lưu trên thiết bị, việc xóa ứng dụng, đặt lại thiết bị hoặc đổi thiết bị có thể khiến tài khoản hoặc tiến trình không thể khôi phục. Nếu có tính năng liên kết tài khoản hỗ trợ khôi phục, hãy làm theo hướng dẫn của tính năng đó.",
                "Bạn chịu trách nhiệm quản lý tài khoản và thiết bị của mình. Bạn không được chia sẻ tài khoản với người khác hoặc sử dụng tài khoản không đúng cách.",
            ]),
            ("Điều 3. Dịch vụ và nội dung trò chơi", [
                "Dịch vụ bao gồm các tính năng được giới thiệu trong trò chơi, chẳng hạn chơi game, lưu tài khoản và tiến trình, hiển thị hồ sơ và xếp hạng, quảng cáo nhận thưởng và phần thưởng khi xem quảng cáo. Tính năng khả dụng có thể khác nhau tùy thiết bị, hệ điều hành, khu vực và trạng thái dịch vụ.",
                "Tiền tệ, vật phẩm, anh hùng, rune, kỹ năng và nội dung số khác trong trò chơi được cung cấp để sử dụng trong Dịch vụ. Trừ khi có thông báo khác, nội dung này không có giá trị tiền mặt, không thể đổi thành tiền, chuyển sang tài khoản khác hoặc bán. Nếu có nội dung trả phí, giá, điều kiện cung cấp và cách hoàn tiền hoặc hủy sẽ được nêu trên màn hình mua hàng và theo chính sách của cửa hàng liên quan, đồng thời bảo đảm các quyền người dùng được luật quy định.",
                "Khi việc hoàn tiền cho giao dịch mua ngọc được xác nhận, số ngọc đã cấp cho giao dịch đó sẽ được trừ khỏi tài khoản. Nếu bạn đã sử dụng ngọc và số dư không đủ, số dư ngọc có thể trở thành số âm. Việc hoàn tiền và trừ ngọc tuân theo pháp luật hiện hành và chính sách của cửa hàng tương ứng.",
                "Phần thưởng khi xem quảng cáo tùy thuộc phản hồi của nhà cung cấp quảng cáo và việc Dịch vụ xác minh. Nếu quảng cáo không phát hoặc phần thưởng không được cấp, hãy liên hệ komopirates@gmail.com.",
            ]),
            ("Điều 4. Nghĩa vụ của người dùng", [
                "Bạn phải tuân thủ luật áp dụng, các Điều khoản này và thông báo trong trò chơi. Bạn không được xâm phạm quyền hoặc quyền riêng tư của người khác; sử dụng công cụ gian lận, phần mềm sửa đổi hoặc tự động hóa; lợi dụng tài khoản, xếp hạng, phần thưởng hoặc hệ thống thanh toán; hoặc cản trở máy chủ hay quyền truy cập Dịch vụ của người dùng khác.",
                "Không đưa dữ liệu cá nhân, như thông tin liên hệ hoặc địa chỉ có thể nhận diện bạn hay người khác, vào tên hồ sơ hoặc thông tin hiển thị cho người dùng khác. Nếu phát hiện vi phạm, Công ty có thể áp dụng biện pháp cần thiết để bảo vệ Dịch vụ.",
            ]),
            ("Điều 5. Thay đổi và gián đoạn Dịch vụ", [
                "Công ty có thể thay đổi hoặc tạm ngừng toàn bộ hay một phần Dịch vụ để cập nhật, bảo trì, áp dụng biện pháp bảo mật, xử lý sự cố, giải quyết vấn đề về kết nối hoặc nền tảng, hoặc đáp ứng nhu cầu vận hành. Nếu thay đổi hoặc chấm dứt đã dự kiến ảnh hưởng đáng kể đến người dùng, Công ty sẽ thông báo trước trong phạm vi có thể bằng thông báo trong trò chơi hoặc trên màn hình Dịch vụ.",
                "Khi chấm dứt Dịch vụ, Công ty sẽ thông báo cách xử lý nội dung trả phí và tiền tệ còn lại theo luật áp dụng và chính sách của cửa hàng liên quan.",
            ]),
            ("Điều 6. Hạn chế và xóa tài khoản", [
                "Bạn có thể yêu cầu xóa tài khoản trong phần cài đặt trò chơi hoặc gửi yêu cầu đến komopirates@gmail.com. Sau yêu cầu sẽ có thời gian chờ 7 ngày; khi hết thời gian này, quy trình xóa tài khoản, dữ liệu tiến trình và hồ sơ xếp hạng sẽ bắt đầu. Đăng nhập lại cùng tài khoản trong thời gian chờ sẽ hủy yêu cầu. Sau khi xóa hoàn tất, tài khoản và dữ liệu trò chơi không thể khôi phục. Thông tin phải lưu theo luật và dữ liệu tối thiểu cần cho bảo mật, ngăn chặn lạm dụng có thể được lưu riêng.",
                "Nếu bạn vi phạm các Điều khoản này hoặc luật áp dụng, hoặc gây rủi ro nghiêm trọng cho hoạt động hay an toàn của Dịch vụ, Công ty có thể cảnh báo, hạn chế tính năng, đình chỉ tài khoản hoặc chấm dứt thỏa thuận sử dụng tùy mức độ và tính cấp thiết. Khi có thể, Công ty sẽ nêu lý do và cách khiếu nại.",
            ]),
            ("Điều 7. Sở hữu trí tuệ", [
                "Quyền đối với Dịch vụ và mã trò chơi, màn hình, nhân vật, đồ họa, âm nhạc, văn bản và nhãn hiệu thuộc về Công ty hoặc chủ sở hữu hợp pháp. Bạn chỉ được sử dụng Dịch vụ và nội dung trong phạm vi cần thiết để chơi game cá nhân. Không được sao chép, phân phối, sửa đổi hoặc bán nếu không có sự cho phép trước của chủ sở hữu hoặc ngoài trường hợp luật cho phép.",
            ]),
            ("Điều 8. Bảo vệ dữ liệu cá nhân", [
                "Công ty xử lý dữ liệu cá nhân theo Chính sách quyền riêng tư và luật áp dụng. Bạn có thể xem Chính sách quyền riêng tư trước khi sử dụng Dịch vụ.",
            ]),
            ("Điều 9. Trách nhiệm và luật áp dụng", [
                "Công ty sẽ cố gắng cung cấp Dịch vụ ổn định trong phạm vi luật áp dụng cho phép. Các Điều khoản này không giới hạn trách nhiệm đối với thiệt hại do hành vi cố ý hoặc sơ suất của Công ty, cũng như các quyền mà pháp luật bảo đảm cho người tiêu dùng.",
                "Các Điều khoản này được giải thích theo pháp luật của Đại Hàn Dân Quốc. Tranh chấp liên quan đến Dịch vụ sẽ được giải quyết tại cơ quan hoặc tòa án có thẩm quyền theo luật áp dụng.",
            ]),
            ("Điều 10. Công ty và liên hệ", [
                "Công ty: Komopirates (코모파이러츠)",
                "Địa chỉ: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Hàn Quốc",
                "Liên hệ: komopirates@gmail.com",
            ]),
        ],
    },
}
