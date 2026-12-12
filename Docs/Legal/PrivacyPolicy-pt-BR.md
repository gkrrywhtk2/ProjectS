# Shoot Shoot Hero — Política de Privacidade

**Vigência: 12 de dezembro de 2026**

A Komopirates trata dados pessoais para identificar contas de Shoot Shoot Hero e salvar o progresso. A seção 1 explica o consentimento inicial. As demais detalham vinculação, pagamentos, anúncios e suporte.

## 1. Consentimento para coleta e uso no primeiro acesso

As **finalidades** da coleta e do uso são criar conta de convidado, verificar a sessão, salvar e restaurar progresso, moedas e itens e oferecer perfis e classificações.

Os **dados coletados** incluem identificadores de convidado, jogador (UID) e sessão de autenticação e conexão, nome exibido, ícone, idioma, região, progresso e recompensas. Incluem tutorial, fases, heróis, runas, habilidades, moedas, itens, prêmios resgatados e classificações.

**Conservamos e usamos os dados enquanto existir a conta.** Após o pedido de encerramento, aguardamos 7 dias antes de iniciar a exclusão. Com a revogação, interrompemos o tratamento baseado no consentimento e destruímos sem demora os dados sem outra base de conservação. Consulte a seção 9 sobre registros legais e exceções.

**Você pode recusar o consentimento.** Sem ele não podemos autenticar a conta nem salvar no servidor, portanto **não será possível iniciar o jogo.** Vinculação, compras e suporte são escolhas separadas. Veja a seção 5 sobre anúncios.

Na Coreia, menores de 14 anos devem consultar a seção 13 sobre o consentimento do representante antes de concordar.

A base é o consentimento do art. 15, parágrafo 1, inciso 1 da Lei de Proteção de Informações Pessoais da Coreia. Distinguimos abaixo obrigações contratuais e legais e tratamentos sujeitos a consentimento separado.

## 2. Dados de conexão e informações visíveis

Para compatibilidade, conexão, manutenção da sessão, controle de acessos simultâneos e erros de transmissão, tratamos plataforma (iOS/Android), versão e compilação, modelo, horário de conexão, código de país ou região, IP e outros dados de rede e resultados de solicitações conforme necessário ao serviço (art. 15.1.4).

O servidor pode estimar o país pelo IP. A função de consulta não armazena o próprio endereço. Registros operacionais e dados de rede dos anúncios são descritos abaixo.

Outros jogadores podem ver nome, ícone, posição e pontuação em perfis e classificações. Evite contatos, nome real, endereço ou dados identificáveis no nome.

O dispositivo guarda idioma, estado da sessão e versões aceitas dos termos e do consentimento para futuros acessos. Desinstalar ou trocar de dispositivo não exclui por si só a conta no servidor nem revoga o consentimento.

## 3. Vinculação e acesso com Google ou Apple

Mediante solicitação tratamos o necessário para autenticar a conta externa e continuar a partida (art. 15.1.4). Sem vínculo, trocar de dispositivo ou recuperar a conta por esse método pode ser difícil.

No acesso com Google, o aplicativo envia ao servidor um token de identidade com identificador único e possivelmente e-mail. Após verificação usamos o hash do identificador para o vínculo. Não mantemos token original, e-mail ou nome como dados da conta do jogo.

Com Apple enviamos e validamos o token de identidade e o código de autorização e vinculamos o hash do identificador. Podemos guardar um token de atualização criptografado para revogar a autorização no encerramento.

Mantemos os dados de vínculo pelo tempo necessário à sua manutenção ou remoção. Dados de acesso podem ficar em armazenamento seguro, como Keychain no iOS. Sessões desnecessárias expiram ou são invalidadas. Ao encerrar a conta excluímos vínculos e revogamos autorizações quando necessário.

## 4. Compras, entrega, restauração e reembolsos

Associamos o UID às transações para verificar pagamentos, entregar e restaurar produtos e evitar duplicidade e erros de reembolso (art. 15.1.4). O servidor não recebe números de cartão ou conta bancária.

No Google Play verificamos token de compra, nome do pacote, IDs do produto e pedido, valor de vinculação, hora e estado da compra. Tokens pendentes podem ficar temporariamente no dispositivo. O servidor registra o hash após a verificação, criptografa originais à espera do processamento de consumo de compras de gemas e os remove da fila ao concluir.

Na App Store podemos tratar dados assinados pela Apple, IDs da transação e transação original, aplicativo e produto, hora, estado e token de vinculação à conta. Verificamos transações também em restaurações, reembolsos e reversões.

Registramos por transação gemas entregues, atribuição, restauração e retirada do benefício sem anúncios e reembolsos. Usamos esses dados conforme necessário para verificar compras e manter direitos. Registros legais seguem a seção 9.

## 5. Anúncios premiados e privacidade

No Android e iOS usamos a User Messaging Platform (UMP) do Google para verificar requisitos regionais e permissão para solicitar anúncios. Ao iniciar ou preparar anúncios, podemos atualizar o consentimento, guardar escolhas no dispositivo e enviar sinais ao Google.

Quando permitido solicitar anúncios, o SDK do Google Mobile Ads pode tratar IP e localização aproximada inferida, identificadores de dispositivo e publicidade, aberturas, interações, impressões, visualizações, desempenho e diagnósticos para veiculação, medição, análise e prevenção de fraudes. Os dados variam com o sistema, as configurações e escolhas.

Quando necessário, mostramos opções antes de solicitar anúncios. Se o Google exigir que possam ser revistas, elas ficam disponíveis nas configurações do jogo. Também é possível gerenciar identificadores de publicidade nas configurações de privacidade do dispositivo.

É possível jogar sem ver anúncios. As escolhas podem alterar a oferta ou impedir a visualização e o recebimento da recompensa. Registramos tipo, horário, quantidade de resgates e resultado no progresso para entregar prêmios e evitar duplicidade.

## 6. Suporte e disputas

O rascunho do e-mail de suporte pode incluir automaticamente o UID. Ao enviar, recebemos endereço, UID, conteúdo e anexos. Abrir a tela de redação não envia o e-mail.

Usamos apenas o necessário para responder, verificar contas, tratar pagamentos, recuperação e disputas. Consultas contratuais baseiam-se no art. 15.1.4 e a conservação legal no art. 15.1.2. Informações insuficientes podem impedir o atendimento.

Destruímos sem demora as mensagens comuns após resposta e acompanhamento. Registros de disputas ou exigidos por lei permanecem só para os respectivos fins e prazos. Não envie senhas, números de pagamento, cópias integrais de documentos de identidade nem dados alheios.

## 7. Prestadores e serviços externos

Confiamos à Amazon Web Services (AWS) autenticação, solicitações, armazenamento, registros e entrega deste site. Usamos Cognito, API Gateway, Lambda, DynamoDB e outros serviços. A região principal para contas e progresso é Seul, Coreia. Definimos escopo e salvaguardas e supervisionamos o tratamento.

Só fornecemos dados a terceiros quando permitido, por exemplo por lei ou consentimento separado. Acesso externo, compras e anúncios podem envolver trocas dos dados das seções 3 a 5. As políticas dos fornecedores também regem o tratamento que realizam por conta própria.

Este site não utiliza cadastro, formulários, anúncios, ferramentas de análise ou cookies. O AWS CloudFront pode tratar IP, hora e caminho da solicitação e navegador para entregar páginas. O registro padrão de acessos está desativado.

## 8. Tratamento internacional

Mesmo com armazenamento principal na Coreia, acesso externo, verificação de compras, anúncios e e-mail podem envolver tratamento em outros países, inclusive nos Estados Unidos. Solicitações e notificações podem transmitir informações por conexões de internet criptografadas.

Google e Google Play podem tratar identificadores das seções 3 e 4 ao autenticar, verificar, restaurar e reembolsar. UMP e Google Mobile Ads podem tratar os dados da seção 5 ao atualizar o consentimento, solicitar e exibir anúncios. O Gmail pode tratar os da seção 6 para entregar e armazenar mensagens. Consulte [política e contato do Google](https://policies.google.com/privacy?hl=ko).

Apple e App Store podem tratar dados das seções 3 e 4 ao autenticar, desvincular, verificar, restaurar ou reembolsar. Consulte [política e contato da Apple](https://www.apple.com/kr/legal/privacy/) sobre tratamento e conservação próprios.

Seguimos o art. 28-8 da lei coreana para transferências internacionais. Antes de obter consentimento separado quando necessário, informamos dados, país, momento, método, destinatário e contato, finalidade, período de conservação e uso, formas e efeitos da recusa.

Você pode optar por não vincular, não comprar ou recusar consentimento separado. Os respectivos recursos de conta, compra ou anúncios podem ficar indisponíveis. Para interromper o tratamento ou revogar o consentimento escreva a [komopirates@gmail.com](mailto:komopirates@gmail.com).

## 9. Conservação e registros legais

Mantemos conta, perfil, progresso, recompensas e classificações enquanto a conta existir e excluímos conforme a seção 10. Registros legais são separados e usados apenas para os fins previstos.

Segundo o art. 6 da lei coreana de defesa do consumidor no comércio eletrônico e o art. 6 do decreto regulamentar, guardamos quando obrigatório contratos e desistências e registros de pagamentos e entregas por 5 anos cada grupo, reclamações e disputas por 3 anos e registros de divulgação e publicidade por 6 meses (art. 15.1.2 da lei de proteção de dados).

Os registros de produção são excluídos automaticamente após 14 dias para a API de autenticação de convidados, 90 dias para a API da temporada de chefes e 30 dias para processos de compra no Google Play. Revisamos separadamente diagnósticos temporários sem expiração automática e os apagamos quando desnecessários.

Para evitar reconexões ou vínculos involuntários após o encerramento, podemos guardar identificadores mínimos e horário de encerramento em separado. Usamos esses dados apenas para evitar reconexões e abusos e os destruímos quando deixam de ser necessários.

## 10. Solicitar a exclusão da conta de Shoot Shoot Hero

Nas configurações, abra Conta, escolha excluir a conta e siga as instruções. É possível pedir por e-mail mesmo após desinstalar ou perder o acesso.

**Para pedir por e-mail**, escreva a [komopirates@gmail.com](mailto:komopirates@gmail.com) com o assunto “Pedido de exclusão de conta de Shoot Shoot Hero” e indique seu UID se souber. Caso contrário, indique o método de acesso vinculado ou outros detalhes para orientarmos a verificação. Não envie senhas ou códigos de verificação.

Após verificar e registrar o pedido há 7 dias de carência. **Entrar novamente na mesma conta nesse período cancela o pedido.** Desinstalar ou sair da conta externa não solicita exclusão.

Depois iniciamos a exclusão da conta, vínculos, perfil, progresso e classificações. Dados e moedas excluídos não são recuperáveis. Registros da seção 9 e os administrados diretamente por lojas ou provedores externos têm tratamento separado.

Para atrasos ou confirmação, escreva ao endereço acima. Informaremos a situação e os resultados verificáveis. As contas Google e Apple permanecem. Peça reembolsos separadamente segundo a seção 9 dos Termos.

## 11. Destruição e segurança

Ao fim dos prazos ou atingidos os fins, identificamos dados desnecessários, separamos os de conservação obrigatória e destruímos o restante sem demora. Apagamos arquivos eletrônicos de forma irreversível e trituramos ou incineramos o papel.

Limitamos o acesso conforme a necessidade profissional. Usamos criptografia e controle de acesso nas comunicações com o servidor e no armazenamento em nuvem e verificamos permissões e configurações.

## 12. Direitos de jogadores e representantes

Você, seu representante legal ou procurador autorizado podem solicitar acesso, correção, exclusão, suspensão ou revogação do consentimento a [komopirates@gmail.com](mailto:komopirates@gmail.com), indicando pedido e dados. Pedimos apenas o mínimo para verificar identidade ou poderes.

Revogação de consentimento e encerramento podem ser solicitados separadamente. Revogar o consentimento para autenticação e armazenamento essenciais pode impedir a continuação do jogo. Altere as opções de anúncios conforme a seção 5.

Respondemos nos prazos legais. Se a conservação obrigatória ou outro motivo impedir o atendimento integral, explicaremos alcance, razões e como contestar. É possível solicitar nova análise pelo mesmo canal.

## 13. Dados de menores

O jogo destina-se a pessoas a partir de 13 anos. Atualmente o aplicativo não coleta datas de nascimento nem verifica idade ou consentimento do representante legal.

Na Coreia, jogadores de 13 anos são menores de 14. Se o tratamento exigir consentimento, devemos obter e verificar o do representante legal. A classificação da loja ou a confirmação do menor não o substitui.

Se a verificação for necessária, aguarde sua conclusão antes de se cadastrar. Se suspeitar de tratamento sem consentimento adequado, avise [komopirates@gmail.com](mailto:komopirates@gmail.com). Investigaremos e adotaremos medidas como suspensão ou exclusão.

## 14. Contato e recursos

A responsável pelo tratamento é a Komopirates, 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea. Envie dúvidas e pedidos de exercício de direitos a [komopirates@gmail.com](mailto:komopirates@gmail.com).

Na Coreia, procure o [Centro de Denúncias de Violações de Privacidade](https://privacy.kisa.or.kr/) (118 sem prefixo) para consulta ou denúncia ou o [Comitê de Mediação de Conflitos sobre Informações Pessoais](https://www.kopico.go.kr/) (1833-6972) para mediação.

## 15. Alterações da política

Publicamos aqui mudanças e data de vigência quando mudam leis, serviço ou tratamento. Anunciamos previamente mudanças relevantes para seus direitos, inclusive no jogo, e obtemos consentimento adicional necessário antes do novo tratamento.

---

**Komopirates (코모파이러츠) · 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea**

Contato: [komopirates@gmail.com](mailto:komopirates@gmail.com)
