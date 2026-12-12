# Shoot Shoot Hero — Política de privacidad

**Fecha de entrada en vigor: 12 de diciembre de 2026**

Komopirates trata datos personales para identificar las cuentas de Shoot Shoot Hero y guardar el progreso. La sección 1 explica el consentimiento inicial. Las demás describen por separado vinculación, pagos, anuncios y consultas.

## 1. Consentimiento inicial para recopilar y usar datos

Las **finalidades** de la recopilación y el uso son crear una cuenta de invitado, verificar la sesión, guardar y restaurar progreso, monedas y objetos y ofrecer perfiles y clasificaciones.

Los **datos recopilados** incluyen identificadores de invitado, jugador (UID) y sesión de autenticación y conexión, nombre visible, ícono, idioma, región, progreso y recompensas. Abarcan tutorial, etapas, héroes, runas, habilidades, monedas, objetos, premios reclamados y clasificaciones.

**Conservamos y usamos estos datos mientras exista la cuenta.** Tras 7 días de gracia iniciamos la eliminación solicitada. Si retiras el consentimiento, cesamos el tratamiento correspondiente y destruimos sin demora los datos sin otro fundamento de conservación. Consulta la sección 9 sobre registros legales y excepciones.

**Puedes negarte a dar tu consentimiento.** Sin él no podemos autenticarte ni guardar en el servidor, por lo que **no podrás iniciar el juego.** La vinculación, las compras y las consultas se eligen por separado. Para anuncios, consulta la sección 5.

Si estás en Corea y tienes menos de 14 años, consulta antes la sección 13 sobre consentimiento del representante legal.

La base es el consentimiento conforme al art. 15.1.1 de la Ley de Protección de Información Personal de Corea. A continuación distinguimos obligaciones contractuales y legales y tratamientos que requieren consentimiento separado.

## 2. Conexión e información visible

Por necesidades del servicio (art. 15.1.4) tratamos plataforma (iOS/Android), versión y compilación, modelo, hora de conexión, código de país o región, IP y otros datos de red y resultados de solicitudes para comprobar compatibilidad, conectar, mantener sesiones, controlar accesos simultáneos y resolver errores de transmisión.

El servidor puede deducir el código del país a partir de la IP sin que la función de consulta guarde la dirección. Más adelante se describen los registros operativos y los datos de red publicitarios.

Otros jugadores pueden ver nombre, ícono, posición y puntuación en perfiles y clasificaciones. Evita datos de contacto, nombres reales, direcciones e identificadores personales en tu nombre.

El dispositivo guarda idioma, estado de sesión y versiones aceptadas de las condiciones y el consentimiento para futuros inicios. Desinstalar o cambiar de dispositivo no elimina por sí solo la cuenta del servidor ni retira el consentimiento.

## 3. Vinculación e inicio con Google o Apple

Cuando lo solicitas, tratamos datos para autenticar la cuenta externa y continuar tu partida (art. 15.1.4). Sin vincularla, puede resultar difícil cambiar de dispositivo o recuperar la partida con ese método.

Al usar Google, la app envía al servidor un token de identidad que puede incluir correo y el identificador único. Tras verificarlo vinculamos el hash del identificador. No conservamos el token original, correo ni nombre como datos de la cuenta del juego.

Al usar Apple, enviamos y verificamos el token de identidad y código de autorización y vinculamos el hash del identificador. Podemos guardar cifrado el token de actualización para revocar la autorización al cerrar la cuenta.

Conservamos los datos de vinculación el tiempo necesario para mantenerla o eliminarla. Los datos de sesión pueden guardarse en el almacenamiento seguro del dispositivo, como Keychain en iOS. Invalidamos o dejamos expirar sesiones innecesarias. Al cerrar la cuenta borramos vínculos y revocamos autorizaciones cuando corresponde.

## 4. Compras, entrega, restauración y reembolsos

Asociamos el UID con transacciones para verificar pagos, entregar y restaurar productos y evitar duplicados o errores de reembolso (art. 15.1.4). El servidor no recibe números de tarjeta ni de cuenta bancaria.

En Google Play comprobamos token de compra, paquete, identificadores de producto y pedido, valor de vinculación, hora y estado. Los tokens pendientes pueden quedar temporalmente en el dispositivo. El servidor registra su hash tras verificarlos, cifra los originales pendientes de consumo de compras de gemas y los retira de la cola al terminar.

En la App Store podemos tratar transacciones firmadas por Apple, identificadores de transacción y transacción original, app y producto, hora, estado y token de vinculación. Verificamos transacciones también al restaurar, reembolsar o revertir reembolsos.

Registramos por transacción las gemas entregadas, la asignación, restauración o retiro de la eliminación de anuncios y los reembolsos. Conservamos lo necesario para verificar compras y mantener derechos. Los registros legales siguen la sección 9.

## 5. Anuncios con recompensa y privacidad

En Android e iOS, User Messaging Platform (UMP) de Google comprueba los requisitos regionales y si se pueden solicitar anuncios. Al iniciar o preparar anuncios podemos actualizar el consentimiento, guardar opciones en el dispositivo y enviar señales a Google.

Cuando se permite solicitar anuncios, el SDK de Google Mobile Ads puede tratar IP y ubicación aproximada derivada, identificadores del dispositivo y publicidad, inicios, interacciones, impresiones, vistas, rendimiento y diagnósticos para distribución, medición, análisis y prevención de fraude. Depende del sistema, la configuración y tus decisiones.

Mostramos opciones antes de solicitar anuncios cuando corresponde. Si Google exige permitir cambios, podrás revisarlas en los ajustes del juego. También puedes gestionar identificadores publicitarios en la privacidad del dispositivo.

Puedes jugar sin ver anuncios. Tus elecciones pueden cambiar los anuncios disponibles o impedir que veas alguno y recibas la recompensa. Registramos tipo, hora, cantidad de solicitudes y resultado para entregar recompensas y evitar duplicados.

## 6. Consultas y controversias

El borrador del correo de soporte puede incluir tu UID automáticamente. Solo cuando envías el mensaje recibimos dirección, UID, contenido y archivos adjuntos. Abrir el borrador no lo envía.

Usamos lo imprescindible para responder, verificar cuentas, gestionar pagos, recuperación y disputas. El art. 15.1.4 cubre las consultas contractuales y el 15.1.2 la conservación legal. Si faltan datos quizá no podamos atender algunas solicitudes.

Destruimos sin demora la correspondencia ordinaria al concluir la respuesta y el seguimiento. Limitamos el resto a los fines y plazos de disputas u obligaciones legales. No envíes contraseñas, números de pago, copias completas de documentos de identidad ni datos ajenos.

## 7. Encargados y servicios externos

Encomendamos a Amazon Web Services (AWS) autenticación, solicitudes, almacenamiento, registros y distribución del sitio. Usamos Cognito, API Gateway, Lambda y DynamoDB, entre otros. La región principal para cuentas y progreso es Seúl, Corea. Definimos alcance y salvaguardas y supervisamos el tratamiento.

Solo comunicamos datos a terceros cuando está permitido, por ejemplo por ley o consentimiento separado. El inicio externo, las compras y los anuncios pueden implicar intercambio de los datos de las secciones 3 a 5. Las políticas de cada proveedor también rigen su propio tratamiento.

Este sitio no usa registro, formularios, anuncios, herramientas de análisis ni cookies. AWS CloudFront puede procesar IP, hora y ruta de solicitud y navegador al entregar las páginas. El registro estándar de accesos está desactivado.

## 8. Tratamiento internacional

Aunque almacenamos principalmente en Corea, el inicio externo, la verificación de compras, los anuncios y el correo pueden implicar tratamiento en otros países, incluido Estados Unidos. Las solicitudes y notificaciones pueden transmitir información por conexiones cifradas de internet.

Google y Google Play pueden tratar identificadores de las secciones 3 y 4 al autenticar, verificar, restaurar y reembolsar. UMP y Google Mobile Ads pueden tratar datos de la sección 5 al actualizar el consentimiento, solicitar y mostrar anuncios. Gmail puede tratar los de la sección 6 al entregar y guardar correos. Consulta [política y contacto de Google](https://policies.google.com/privacy?hl=ko).

Apple y la App Store pueden tratar datos de las secciones 3 y 4 para autenticar, desvincular, verificar, restaurar y reembolsar. Para su tratamiento y conservación, consulta [política y contacto de Apple](https://www.apple.com/kr/legal/privacy/).

Seguimos el art. 28-8 de la ley coreana para transferencias internacionales. Cuando se requiere consentimiento separado informamos antes sobre datos, país, momento, método, destinatario, contacto, finalidad, período de uso y conservación, procedimiento y efectos de la negativa.

Puedes no vincular, no comprar o denegar el consentimiento separado. Podrían quedar inhabilitados la vinculación, las compras o los anuncios correspondientes. Para suspender el tratamiento o retirar el consentimiento escribe a [komopirates@gmail.com](mailto:komopirates@gmail.com).

## 9. Conservación y registros legales

Conservamos cuenta, perfil, progreso, recompensas y clasificaciones mientras exista la cuenta y los eliminamos según la sección 10. Los registros legales se separan y se usan únicamente con sus fines previstos.

Según el art. 6 de la ley coreana de protección del consumidor en comercio electrónico y el art. 6 de su decreto, conservamos cuando corresponde contratos y desistimientos y registros de pagos y entregas durante 5 años cada grupo, quejas y disputas durante 3 años y registros de presentación y publicidad durante 6 meses (art. 15.1.2 de la ley de protección de datos).

Los registros de producción se eliminan automáticamente a los 14 días para la API de autenticación de invitados, 90 días para la API de temporada de jefes y 30 días para procesos de compra en Google Play. Revisamos aparte los diagnósticos temporales sin vencimiento automático y los borramos cuando dejan de ser necesarios.

Para evitar reconexiones o vínculos involuntarios tras el cierre, podemos guardar por separado identificadores mínimos y la fecha y hora del cierre. Se usan únicamente para evitar reconexiones y abusos y se destruyen cuando ya no hacen falta.

## 10. Solicitar la eliminación de una cuenta de Shoot Shoot Hero

En Ajustes, abre Cuenta, elige eliminar la cuenta y sigue las instrucciones. También puedes solicitarlo por correo si desinstalaste la app o no puedes iniciar sesión.

**Para solicitarlo por correo**, escribe a [komopirates@gmail.com](mailto:komopirates@gmail.com) con el asunto «Solicitud de eliminación de cuenta de Shoot Shoot Hero» y tu UID si lo conoces. Si no, indica por ejemplo el método vinculado y te guiaremos en la verificación. No envíes contraseñas ni códigos de verificación.

Tras verificar y registrar la solicitud hay 7 días de gracia. **Volver a entrar en la misma cuenta en ese período cancela la solicitud.** Desinstalar o cerrar sesión externa no solicita la eliminación.

Después iniciamos la eliminación de cuenta, vínculos, perfil, progreso y clasificaciones. Los registros y monedas eliminados no se recuperan. Se tratan aparte los registros de la sección 9 y los gestionados directamente por tiendas y proveedores externos.

Consulta por demoras o confirmación en el correo indicado. Comunicaremos el estado y resultado que podamos verificar. Las cuentas de Google y Apple permanecen. Solicita reembolsos por separado según la sección 9 de los Términos.

## 11. Destrucción y seguridad

Al vencer los plazos o cumplirse los fines, identificamos datos innecesarios, separamos los exigidos por ley y destruimos el resto sin demora. Borramos archivos electrónicos de forma irreversible y trituramos o incineramos documentos físicos.

Limitamos los accesos según las tareas. Aplicamos cifrado y controles de acceso en las comunicaciones del servidor y almacenamiento en la nube y revisamos permisos y configuración.

## 12. Derechos de usuarios y representantes

Tú, tu representante legal o un apoderado pueden solicitar acceso, rectificación, eliminación, suspensión o retiro del consentimiento a [komopirates@gmail.com](mailto:komopirates@gmail.com) indicando solicitud y datos afectados. Pedimos solo lo mínimo para verificar identidad o representación.

Puedes retirar el consentimiento y solicitar el cierre por separado. Retirarlo para autenticación y almacenamiento esenciales puede impedir seguir jugando. Modifica tus preferencias de anuncios según la sección 5.

Respondemos en los plazos legales. Si la conservación obligatoria u otro motivo impide cumplir plenamente, explicaremos alcance, motivos y vías de apelación. Puedes solicitar reconsideración por el mismo medio.

## 13. Datos de menores

El juego se dirige a personas de 13 años o más. La app actualmente no recopila fechas de nacimiento ni verifica edad o consentimiento del representante.

En Corea, los jugadores de 13 son menores de 14 años. Cuando el tratamiento exige consentimiento, debemos obtener y verificar el del representante legal. La clasificación de la tienda o la confirmación del menor no lo sustituyen.

Si necesitas verificación, espera a que termine antes de registrarte. Si sospechas que se trataron datos sin consentimiento adecuado, escribe a [komopirates@gmail.com](mailto:komopirates@gmail.com). Investigaremos y tomaremos medidas como suspender el tratamiento o eliminar los datos.

## 14. Contacto y recursos

Komopirates es responsable del tratamiento, con domicilio en 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea. Para consultas y ejercicio de derechos escribe a [komopirates@gmail.com](mailto:komopirates@gmail.com).

En Corea puedes consultar o denunciar ante el [Centro de Denuncias de Infracciones de Privacidad](https://privacy.kisa.or.kr/) (118 sin prefijo) o solicitar mediación al [Comité de Mediación de Disputas de Información Personal](https://www.kopico.go.kr/) (1833-6972).

## 15. Cambios de la política

Publicamos aquí las modificaciones y su fecha de aplicación cuando cambien las leyes, el servicio o el tratamiento. Anunciamos previamente los cambios importantes para tus derechos, incluso en el juego, y obtenemos el consentimiento adicional necesario antes del nuevo tratamiento.

---

**Komopirates (코모파이러츠) · 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea**

Contacto: [komopirates@gmail.com](mailto:komopirates@gmail.com)
