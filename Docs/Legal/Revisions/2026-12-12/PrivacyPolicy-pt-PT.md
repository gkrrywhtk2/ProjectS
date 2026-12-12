# Shoot Shoot Hero — Política de Privacidade

**Entrada em vigor: 12 de dezembro de 2026**

A Komopirates trata dados pessoais para identificar contas de Shoot Shoot Hero e guardar o progresso. A secção 1 explica o consentimento inicial. As demais detalham associação, pagamentos, anúncios e apoio.

## 1. Consentimento para recolha e utilização no primeiro acesso

As **finalidades** da recolha e da utilização são criar conta de convidado, verificar a sessão, guardar e restaurar progresso, moedas e itens e oferecer perfis e classificações.

Os **dados recolhidos** incluem identificadores de convidado, jogador (UID) e sessão de autenticação e ligação, nome apresentado, ícone, idioma, região, progresso e recompensas. Incluem tutorial, fases, heróis, runas, capacidades, moedas, itens, prémios resgatados e classificações.

**Conservamos e utilizamos os dados enquanto existir a conta.** Após o pedido de encerramento, aguardamos 7 dias antes de iniciar a eliminação. Com a revogação, interrompemos o tratamento baseado no consentimento e destruímos sem demora os dados sem outra base de conservação. Consulte a secção 9 sobre registos legais e exceções.

**Pode recusar o consentimento.** Sem ele não podemos autenticar a conta nem guardar no servidor, portanto **não será possível iniciar o jogo.** Associação, compras e apoio são escolhas separadas. Veja a secção 5 sobre anúncios.

Na Coreia, menores de 14 anos devem consultar a secção 13 sobre o consentimento do representante antes de concordar.

A base é o consentimento do art. 15, parágrafo 1, inciso 1 da Lei de Proteção de Informações Pessoais da Coreia. Distinguimos abaixo obrigações contratuais e legais e tratamentos sujeitos a consentimento separado.

## 2. Dados de ligação e informações visíveis

Para compatibilidade, ligação, manutenção da sessão, controlo de acessos simultâneos e erros de transmissão, tratamos plataforma (iOS/Android), versão e compilação, modelo, hora de ligação, código de país ou região, IP e outros dados de rede e resultados de pedidos conforme necessário ao serviço (art. 15.1.4).

O servidor pode estimar o país pelo IP. A função de consulta não armazena o próprio endereço. Registos operacionais e dados de rede dos anúncios são descritos abaixo.

Outros jogadores podem ver nome, ícone, posição e pontuação em perfis e classificações. Evite contactos, nome real, endereço ou dados identificáveis no nome.

O dispositivo guarda idioma, estado da sessão e versões aceitas dos termos e do consentimento para futuros acessos. Desinstalar ou mudar de dispositivo não elimina por si só a conta no servidor nem revoga o consentimento.

## 3. Associação e acesso com Google ou Apple

Mediante pedido tratamos o necessário para autenticar a conta externa e continuar a partida (art. 15.1.4). Sem associação, mudar de dispositivo ou recuperar a conta por esse método pode ser difícil.

No acesso com Google, a aplicação envia ao servidor um token de identidade com identificador único e possivelmente e-mail. Após verificação utilizamos o hash do identificador para a associação. Não mantemos token original, e-mail ou nome como dados da conta do jogo.

Com Apple enviamos e validamos o token de identidade e o código de autorização e vinculamos o hash do identificador. Podemos guardar um token de atualização cifrado para revogar a autorização no encerramento.

Mantemos os dados de associação pelo tempo necessário à sua manutenção ou remoção. Dados de acesso podem ficar em armazenamento seguro, como Keychain no iOS. Sessões desnecessárias expiram ou são invalidadas. Ao encerrar a conta eliminamos associações e revogamos autorizações quando necessário.

## 4. Compras, entrega, restauro e reembolsos

Associamos o UID às transações para verificar pagamentos, entregar e restaurar produtos e evitar duplicação e erros de reembolso (art. 15.1.4). O servidor não recebe números de cartão ou conta bancária.

No Google Play verificamos token de compra, nome do pacote, IDs do produto e pedido, valor de associação, hora e estado da compra. Tokens pendentes podem ficar temporariamente no dispositivo. O servidor regista o hash após a verificação, cifra originais à espera do processamento de consumo de compras de gemas e remove-os da fila ao concluir.

Na App Store podemos tratar dados assinados pela Apple, IDs da transação e transação original, aplicação e produto, hora, estado e token de associação à conta. Verificamos transações também em restauros, reembolsos e reversões.

Registamos por transação gemas entregues, atribuição, restauro e retirada do benefício sem anúncios e reembolsos. Utilizamos esses dados conforme necessário para verificar compras e manter direitos. Registos legais seguem a secção 9.

## 5. Anúncios com recompensa e privacidade

No Android e iOS utilizamos a User Messaging Platform (UMP) do Google para verificar requisitos regionais e permissão para pedir anúncios. Ao iniciar ou preparar anúncios, podemos atualizar o consentimento, guardar escolhas no dispositivo e enviar sinais ao Google.

Quando permitido pedir anúncios, o SDK do Google Mobile Ads pode tratar IP e localização aproximada inferida, identificadores de dispositivo e publicidade, aberturas, interações, impressões, visualizações, desempenho e diagnósticos para apresentação, medição, análise e prevenção de fraudes. Os dados variam com o sistema, as definições e escolhas.

Quando necessário, mostramos opções antes de pedir anúncios. Se o Google exigir que possam ser revistas, elas ficam disponíveis nas definições do jogo. Também é possível gerir identificadores de publicidade nas definições de privacidade do dispositivo.

É possível jogar sem ver anúncios. As escolhas podem alterar a oferta ou impedir a visualização e a obtenção da recompensa. Registamos tipo, hora, quantidade de levantamentos e resultado no progresso para entregar prémios e evitar duplicação.

## 6. Apoio e litígios

O rascunho do e-mail de apoio pode incluir automaticamente o UID. Ao enviar, recebemos endereço, UID, conteúdo e anexos. Abrir o ecrã de redação não envia o e-mail.

Utilizamos apenas o necessário para responder, verificar contas, tratar pagamentos, recuperação e litígios. Consultas contratuais baseiam-se no art. 15.1.4 e a conservação legal no art. 15.1.2. Informações insuficientes podem impedir o atendimento.

Destruímos sem demora as mensagens comuns após resposta e acompanhamento. Registos de litígios ou exigidos por lei permanecem só para os respetivos fins e prazos. Não envie palavras-passe, números de pagamento, cópias integrais de documentos de identidade nem dados alheios.

## 7. Prestadores e serviços externos

Confiamos à Amazon Web Services (AWS) autenticação, pedidos, armazenamento, registos e entrega deste site. Utilizamos Cognito, API Gateway, Lambda, DynamoDB e outros serviços. A região principal para contas e progresso é Seul, Coreia. Definimos âmbito e salvaguardas e supervisionamos o tratamento.

Só fornecemos dados a terceiros quando permitido, por exemplo por lei ou consentimento separado. Acesso externo, compras e anúncios podem envolver trocas dos dados das secções 3 a 5. As políticas dos fornecedores também regem o tratamento que realizam por conta própria.

Este site não utiliza registo, formulários, anúncios, ferramentas de análise ou cookies. O AWS CloudFront pode tratar IP, hora e caminho do pedido e navegador para entregar páginas. O registo padrão de acessos está desativado.

## 8. Tratamento internacional

Mesmo com armazenamento principal na Coreia, acesso externo, verificação de compras, anúncios e e-mail podem envolver tratamento em outros países, inclusive nos Estados Unidos. Solicitações e notificações podem transmitir informações por ligações de internet cifradas.

Google e Google Play podem tratar identificadores das secções 3 e 4 ao autenticar, verificar, restaurar e reembolsar. UMP e Google Mobile Ads podem tratar os dados da secção 5 ao atualizar o consentimento, pedir e apresentar anúncios. O Gmail pode tratar os da secção 6 para entregar e armazenar mensagens. Consulte [política e contacto do Google](https://policies.google.com/privacy?hl=ko).

Apple e App Store podem tratar dados das secções 3 e 4 ao autenticar, desassociar, verificar, restaurar ou reembolsar. Consulte [política e contacto da Apple](https://www.apple.com/kr/legal/privacy/) sobre tratamento e conservação próprios.

Seguimos o art. 28-8 da lei coreana para transferências internacionais. Antes de obter consentimento separado quando necessário, informamos dados, país, momento, método, destinatário e contacto, finalidade, período de conservação e uso, formas e efeitos da recusa.

Pode optar por não associar, não comprar ou recusar consentimento separado. Os respetivos serviços de conta, compra ou anúncios podem ficar indisponíveis. Para interromper o tratamento ou revogar o consentimento escreva a [komopirates@gmail.com](mailto:komopirates@gmail.com).

## 9. Conservação e registos legais

Mantemos conta, perfil, progresso, recompensas e classificações enquanto a conta existir e eliminamos conforme a secção 10. Registos legais são separados e usados apenas para os fins previstos.

Segundo o art. 6 da lei coreana de defesa do consumidor no comércio eletrónico e o art. 6 do decreto regulamentar, guardamos quando obrigatório contratos e desistências e registos de pagamentos e entregas por 5 anos cada grupo, reclamações e litígios por 3 anos e registos de divulgação e publicidade por 6 meses (art. 15.1.2 da lei de proteção de dados).

Os registos de produção são eliminados automaticamente após 14 dias para a API de autenticação de convidados, 90 dias para a API da temporada de chefes e 30 dias para processos de compra no Google Play. Revemos separadamente diagnósticos temporários sem expiração automática e apagamo-los quando desnecessários.

Para evitar novas ligações ou associações involuntárias após o encerramento, podemos guardar identificadores mínimos e hora de encerramento em separado. Utilizamos esses dados apenas para evitar novas ligações e abusos e destruímo-los quando deixam de ser necessários.

## 10. Solicitar a eliminação da conta de Shoot Shoot Hero

Nas definições, abra Conta, escolha eliminar a conta e siga as instruções. É possível pedir por e-mail mesmo após desinstalar ou perder o acesso.

**Para pedir por e-mail**, escreva a [komopirates@gmail.com](mailto:komopirates@gmail.com) com o assunto “Pedido de eliminação de conta de Shoot Shoot Hero” e indique o seu UID se souber. Caso contrário, indique o método de acesso associado ou outros detalhes para orientarmos a verificação. Não envie palavras-passe ou códigos de verificação.

Após verificar e registar o pedido há um prazo de carência de 7 dias. **Voltar a iniciar sessão na mesma conta nesse período cancela o pedido.** Desinstalar ou sair da conta externa não equivale a pedir a eliminação.

Depois iniciamos a eliminação da conta, associações, perfil, progresso e classificações. Dados e moedas eliminados não são recuperáveis. Registos da secção 9 e os geridos diretamente por lojas ou prestadores externos têm tratamento separado.

Para atrasos ou confirmação, escreva ao endereço acima. Informaremos a situação e os resultados verificáveis. As contas Google e Apple permanecem. Peça reembolsos separadamente segundo a secção 9 dos Termos.

## 11. Destruição e segurança

Ao fim dos prazos ou atingidos os fins, identificamos dados desnecessários, separamos os de conservação obrigatória e destruímos o restante sem demora. Apagamos ficheiros eletrónicos de forma irreversível e trituramos ou incineramos o papel.

Limitamos o acesso conforme a necessidade profissional. Utilizamos cifragem e controlo de acesso nas comunicações com o servidor e no armazenamento em nuvem e verificamos permissões e definições.

## 12. Direitos de jogadores e representantes

O titular, o seu representante legal ou um mandatário autorizado podem pedir acesso, correção, eliminação, suspensão ou revogação do consentimento a [komopirates@gmail.com](mailto:komopirates@gmail.com), indicando pedido e dados. Pedimos apenas o mínimo para verificar identidade ou poderes.

Revogação de consentimento e encerramento podem ser solicitados separadamente. Revogar o consentimento para autenticação e armazenamento essenciais pode impedir a continuação do jogo. Altere as opções de anúncios conforme a secção 5.

Respondemos nos prazos legais. Se a conservação obrigatória ou outro motivo impedir o atendimento integral, explicaremos alcance, razões e como contestar. É possível pedir nova análise pelo mesmo canal.

## 13. Dados de menores

O jogo destina-se a pessoas a partir de 13 anos. Atualmente a aplicação não recolhe datas de nascimento nem verifica idade ou consentimento do representante legal.

Na Coreia, jogadores de 13 anos são menores de 14. Se o tratamento exigir consentimento, devemos obter e verificar o do representante legal. A classificação da loja ou a confirmação do menor não o substitui.

Se a verificação for necessária, aguarde a sua conclusão antes de se registar. Se suspeitar de tratamento sem o devido consentimento, contacte [komopirates@gmail.com](mailto:komopirates@gmail.com). Investigaremos e adotaremos medidas como suspensão ou eliminação.

## 14. Contacto e recursos

A entidade responsável pelo tratamento é a Komopirates, 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea. Envie dúvidas e pedidos de exercício de direitos a [komopirates@gmail.com](mailto:komopirates@gmail.com).

Na Coreia, procure o [Centro de Denúncias de Violações de Privacidade](https://privacy.kisa.or.kr/) (118 sem prefixo) para consulta ou denúncia ou o [Comissão de Mediação de Conflitos sobre Informações Pessoais](https://www.kopico.go.kr/) (1833-6972) para mediação.

## 15. Alterações da política

Publicamos aqui mudanças e data de vigência quando mudam leis, serviço ou tratamento. Anunciamos previamente mudanças relevantes para os seus direitos, inclusive no jogo, e obtemos consentimento adicional necessário antes do novo tratamento.

---

**Komopirates (코모파이러츠) · 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea**

Contacto: [komopirates@gmail.com](mailto:komopirates@gmail.com)
