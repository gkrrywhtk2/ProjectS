# Política de Privacidade

**Última atualização: 27 de novembro de 2026**

A Komopirates respeita a sua privacidade e cumpre as leis de proteção de dados aplicáveis. Esta Política explica os dados pessoais tratados pelo nosso jogo para telemóvel e funcionalidades online atuais, bem como por este site de documentos legais, as finalidades, os prazos de conservação e os seus direitos.

## 1. Controlador e contato

Controlador de dados: Komopirates (코모파이러츠)

Endereço: 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, República da Coreia

Dúvidas sobre privacidade e solicitações de direitos: komopirates@gmail.com

## 2. Dados pessoais tratados e finalidades

Tratamos um identificador de conta de convidado e um ID de jogador no servidor para identificar sua conta e autenticar o uso do jogo. O nome de exibição e o ícone de perfil escolhidos por você, idioma e região e dados de jogo — como progresso do tutorial e das fases, heróis, runas, habilidades, moedas e itens disponíveis, histórico de resgate de recompensas e classificações — são usados para salvar e restaurar o estado do jogo e oferecer recursos de perfil e classificação.

Usamos a plataforma do aplicação (iOS ou Android), versão e build do aplicação, modelo do dispositivo, código de país ou região enviado pelo aplicação, horário de acesso e informações de rede necessárias às solicitações do serviço para fornecer o serviço, verificar compatibilidade, diagnosticar erros, manter a segurança e prevenir abusos. O servidor pode usar o endereço IP de uma solicitação para calcular um código de país; o próprio recurso de consulta de país não armazena o endereço IP.

Se escolher o início de sessão Google, a aplicação envia um token de ID Google para o servidor do jogo para autenticar a conta. O token pode conter um identificador da conta Google e informações como o endereço de e-mail, se forem fornecidas pela Google. Após validar a assinatura, o público-alvo e o pedido, o servidor utiliza apenas um hash do identificador estável da Google para associar a conta; não conserva o token original nem os dados de e-mail ou nome como dados da conta.

Para verificar e recuperar compras Google Play, tratamos o token de compra, o nome do pacote da aplicação, o ID do produto, o ID da encomenda, a data e o estado da compra e a quantidade de gemas atribuída. O token fica temporariamente num registo de recuperação no dispositivo até à liquidação. O servidor verifica a compra através da Google Play Developer API e guarda um hash do token e os estados da transação, atribuição, consumo e reembolso. O token original pendente de consumo é cifrado no servidor e removido da fila após o consumo. A Google Play processa dados de cartões ou contas bancárias; o servidor do jogo não os recebe.

No Android, a aplicação atualiza as informações de consentimento através da Google User Messaging Platform (UMP) em cada arranque e apresenta as mensagens de privacidade necessárias antes de pedir anúncios. Quando a Google o exige, as definições disponibilizam uma opção para voltar a abrir as opções de privacidade. A UMP pode guardar a escolha no dispositivo e enviar à Google os sinais de consentimento necessários. O Google Mobile Ads SDK pode tratar o endereço IP e a localização aproximada, interações com a aplicação e anúncios, diagnósticos, ID de publicidade e identificadores do dispositivo. Não pedimos anúncios antes de o fluxo de consentimento os permitir.

Se você entrar em contato conosco, usaremos o endereço de e-mail e a mensagem fornecidos para responder e atender à solicitação. Não envie informações sensíveis nem dados pessoais de outra pessoa, salvo se necessário.

## 3. Operadores e tratamento internacional

As contas e os dados de jogo são tratados em servidores operados com a Amazon Web Services (AWS), incluindo Cognito, API Gateway, Lambda e DynamoDB. A principal região de armazenamento do jogo é Seul, República da Coreia (ap-northeast-2). A AWS trata dados como fornecedora de infraestrutura, na medida necessária para operar o serviço.

A Google trata as informações necessárias para autenticar o token de início de sessão e verificar dados de compras Google Play. Os dados de publicidade e as escolhas de consentimento podem ser enviados à Google através do Google Mobile Ads e da UMP. A Google pode tratá-los nos Estados Unidos e noutros países, de acordo com as suas políticas e práticas de conservação. Mais informações: https://policies.google.com/privacy.

Os dados de publicidade enviados pelo Google Mobile Ads SDK são transferidos para os serviços de publicidade do Google. As solicitações de anúncios são transmitidas pela internet com criptografia. O Google poderá tratar informações relacionadas nos Estados Unidos e em outros países onde opera serviços. As informações transferidas são as informações de publicidade descritas na seção 2, para exibição e medição de anúncios, análises e prevenção de abusos. O tratamento ocorre quando um anúncio é solicitado; a retenção e a exclusão seguem as políticas e definições do Google. Mais informações: https://policies.google.com/privacy.

Este site de documentos legais não usa conta separada, formulário de contato, publicidade, ferramentas de análise ou cookies. Para entregar uma página, o AWS CloudFront poderá tratar endereço IP, horário e caminho da solicitação e informações do navegador. O armazenamento padrão de logs de acesso não está habilitado neste site.

## 4. Retenção e exclusão

Mantemos as informações da conta, do perfil e do progresso do jogo enquanto a conta estiver ativa. Após uma solicitação de exclusão da conta, aplica-se um período de carência de sete dias. Se você entrar novamente na mesma conta durante esse período, a solicitação será cancelada. Depois de sete dias, iniciaremos o processo de exclusão da conta, dos dados de progresso do jogo e dos registros de classificação.

Uma quantidade mínima de informações de identificação poderá ser armazenada separadamente para proteger o serviço e impedir que uma conta excluída seja vinculada novamente. Usaremos essas informações somente quando necessário para evitar recuperação ou novo cadastro da conta ou prevenir abusos, e as excluiremos quando essa finalidade terminar. As informações que precisarmos manter por lei serão armazenadas separadamente pelo período legal exigido.

Os registos operacionais seguem as definições de retenção da AWS de cada serviço. Atualmente, os registos da API de autenticação de convidados em produção são conservados durante 14 dias; os da API da temporada de bosses, durante 90 dias; e os do processamento de compras do Google Play, durante 30 dias. Alguns grupos temporários de registos de diagnóstico não têm expiração automática e necessitam de revisão e limpeza manuais. As consultas por e-mail são conservadas durante o período necessário para as tratar e resolver litígios relacionados, salvo se a lei exigir um prazo maior.

Quando o período de retenção terminar ou as informações deixarem de ser necessárias para a finalidade, nós as destruiremos sem demora de modo que não possam ser recuperadas. Informações mantidas por obrigação legal serão armazenadas e gerenciadas separadamente dos demais dados pessoais.

## 5. Seus direitos e os de representantes legais

Você pode solicitar acesso, correção ou exclusão de seus dados pessoais ou a limitação do tratamento. Pode solicitar a exclusão da conta no jogo ou enviar o pedido para komopirates@gmail.com. Poderemos solicitar o mínimo de informações necessário para confirmar sua identidade e responderemos conforme os procedimentos e prazos da lei aplicável.

O jogo destina-se a utilizadores com 13 anos ou mais. A aplicação atual não recolhe datas de nascimento nem verifica a idade, e não disponibiliza um processo na aplicação para verificar o consentimento do representante legal. Na Coreia do Sul, o tratamento de dados pessoais de menores de 14 anos pode exigir esse consentimento, incluindo para utilizadores de 13 anos. A configuração de público na loja ou uma classificação para todas as idades não substitui esse consentimento.

## 6. Medidas de segurança

A Komopirates limita as permissões de acesso ao necessário, criptografa as comunicações com os servidores e aplica criptografia e controles de acesso aos armazenamentos de dados em nuvem. Os responsáveis administram o acesso aos dados pessoais e às definições do serviço e fazem as verificações necessárias para prevenir incidentes de segurança.

## 7. Alterações nesta Política

Se as leis, o serviço ou nossas práticas de tratamento de dados mudarem, publicaremos a Política revisada neste site. Também usaremos meios razoáveis, como avisos dentro do jogo, para comunicar alterações importantes aos utilizadores.

---

**Komopirates (코모파이러츠) · 93 Hopyeong-ro, Namyangju-si, Gyeonggi-do, Republic of Korea**

Contacto: [komopirates@gmail.com](mailto:komopirates@gmail.com)
