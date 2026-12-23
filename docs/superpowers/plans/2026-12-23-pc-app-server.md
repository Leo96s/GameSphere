# App para PC, PR 1: servidor e site

> Estado em 23/12/2026: concluído.

**Objetivo:** o servidor e o site ficarem prontos para a app de PC: ligar um PC à conta, juntar os jogos instalados e receber sessões de jogo sem contar horas a dobrar.
**Fica de fora:** a app em si (PR 2 a 4), saves completos, ler saves durante o jogo, telemóvel, descarregar a app.

A app será C# com Avalonia, para Windows e Linux. Critérios 88 a 97 em `docs/specs/game-library.md`; riscos em `docs/security/pc-app.md`.

## 1. Ligar um PC (`Features/Devices/`)
Código de confirmação no site, como no RFC 8628. A app nunca vê a palavra-passe.

- `POST /api/devices/pairings`, anónimo. Corpo: `name` (1 a 60, sem caracteres de controlo) e `platform` (`windows` ou `linux`). Resposta: `deviceCode` (32 bytes aleatórios, base64url), `userCode` (`XXXX-XXXX`, só `BCDFGHJKLMNPQRSTVWXZ`), `expiresInSeconds` 600 e `intervalSeconds` 5. Guarda-se só o SHA-256 dos dois. Ao criar, apagam-se os pedidos expirados; com 1000 vivos responde 503 `pairing_unavailable`.
- `GET /api/devices/pairings/{userCode}`, com sessão: `name`, `platform`, `createdAt`. Aceita minúsculas e sem hífen. Errado, expirado, recusado ou já usado dá 404 `pairing_not_found`.
- `POST .../{userCode}/approve` e `POST .../{userCode}/deny`, com sessão: 204. Um pedido só pode ser decidido uma vez. Máximo de 10 PCs por conta: 409 `device_limit`.
- `POST /api/devices/pairings/token`, anónimo. Corpo: `deviceCode`. Por decidir: 400 `pairing_pending`. Expirado, recusado, desconhecido ou já entregue: 400 `pairing_expired`. Aprovado: 200 com `token`, uma única vez, mesmo com dois pedidos ao mesmo tempo. O PC só é criado aqui, por isso a chave nunca fica guardada em claro. O limite de 10 e a conta ativa são verificados de novo, sob o bloqueio do utilizador.
- `GET /api/devices` e `DELETE /api/devices/{id}`, com sessão: `id`, `name`, `platform`, `createdAt`, `lastUsedAt`. PC alheio dá 404 `device_not_found`.
- `GET` e `DELETE /api/devices/current`, só com a chave do PC.
- Limites por minuto: consultar e decidir 10 por utilizador; criar 20 e pedir a chave 120 por endereço.

**Chave:** `gsd_` e 32 bytes aleatórios em base64url, no cabeçalho `Authorization: Device <chave>`. Guarda-se só o SHA-256, com índice único. Expira após 90 dias sem uso, e o PC é então apagado, não aparece na lista nem conta para o limite. Guarda o `AuthVersion` da conta ao ser aprovado: mudar a palavra-passe desliga os PCs, como já termina as sessões. `LastUsedAt` é gravado no máximo uma vez por hora.

**Autorização, recusada por omissão:**
- Um esquema por omissão escolhe entre `Device` (cabeçalho começado por `Device `) e o JWT atual. Assim os limites por utilizador também funcionam com um PC. Com esse cabeçalho, o cookie é ignorado.
- Um PC só entra em endpoints marcados com `[AllowDevice]`; em qualquer outro, incluindo os anónimos, recebe 403. A verificação é num só sítio, antes da autorização, e não depende da política de cada endpoint. O principal do PC não leva função nem email.
- Marcados: `GET /api/library`, `GET /api/library/{id}`, capa, `storage`, `identify-save`, listar e enviar saves, conquistas, `progress`, medalhas, `GET /api/catalog/games`, `POST /api/contact`, os endpoints das secções 2 e 3 e `devices/current`. Não marcados: apagar, descarregar saves, mudar horas ou ficha, Steam, conta e gestão de PCs.

## 2. Jogos instalados (`Features/InstalledGames/`)
- `POST /api/library/installed/match`, até 20 jogos: `title` (1 a 200) e `steamAppId` opcional. Resposta pela mesma ordem: `gameId` se já está na biblioteca, `match` (`catalogId`, `title`, `coverUrl`) e `candidates` (até 5). `match` só existe se o catálogo tiver esse número da Steam, ou exatamente um jogo com o mesmo título simplificado. Com vários iguais, `match` é nulo e vão todos em `candidates`. Nada é gravado na biblioteca.
- `POST /api/library/installed/import`, até 50 jogos: `title`, `catalogId`, `steamAppId` e `minutes` opcionais. Resposta pela mesma ordem: `gameId` e `isNew`. Sob o bloqueio do utilizador; repetir o pedido, ou o mesmo jogo duas vezes no pedido, não repete nada.
- Já existe se bater certo o número da Steam, o do catálogo ou o título simplificado (`SteamService.Simplify`), seja o recebido ou o do catálogo.
- Jogo novo: ficha do catálogo como no `SteamImporter` (sem catálogo, só o título), estado `playing` como na importação da Steam, `steamAppId` guardado. Com a conta Steam ligada, as conquistas da Steam ficam por ler, como na importação da Steam.
- `minutes` entra como fonte `pc`. Num jogo que já existe, só é usado se ainda não houver nenhuma fonte de horas.
- Sem catálogo configurado, funciona só com títulos. Catálogo em falha: 503, sem importar nada.
- Reutilizar o que já existe no `SteamImporter`, sem duplicar a criação da ficha.

## 3. Sessões de jogo (`Features/PlaySessions/`)
`PUT /api/library/{gameId}/sessions/{key:guid}`, corpo `startedAt` (UTC) e `minutes` (total da sessão até agora). A app envia ao abrir (0 minutos), de 5 em 5 minutos e ao fechar. Resposta: `playTime` e `unlocked`, as conquistas de horas ganhas com este pedido. 60 por minuto e por utilizador.

Tabela `PlaySessions`: jogo (apagada com ele), `Key` (única por jogo), `StartedAt`, `Minutes`, `Baseline` e `ReportedAt`.

**Validação** (400 `session_invalid`): começo até 5 minutos no futuro e até 90 dias no passado; minutos entre 0 e o tempo que passou desde o começo, mais 5. Num reenvio vale o começo já guardado. Minutos iguais ou inferiores aos guardados não mudam nada.

**Fonte nova `pc`** em `PlayTimeSource`, com `FollowsSteam` no `PlayTimeRecord`. Tudo sob o bloqueio do utilizador, com `HourAchievements.SyncAsync` na mesma transação.

Em cada envio, com `anterior` = minutos já guardados desta sessão (0 se é nova) e `desde` = `StartedAt` se é nova, ou `ReportedAt`:

1. **Escolher a base**, por esta ordem:
   - a. A fonte escolhida é `manual` ou `file`, com valor M: `pc` passa a M, mesmo que desça, `pc` passa a ser a fonte escolhida e `FollowsSteam` fica falso. As outras sessões do jogo deixam de contar (`Baseline` nulo). Esta fica com base M − `anterior`; mas, se M foi registado depois de `desde`, a base é M − `minutes`, porque o número escrito pode já incluir este tempo.
   - b. A sessão é nova: V é o valor de `pc`, ou o maior entre `pc` e `steam` se `FollowsSteam`. Se `pc` ainda não existe, V é o valor da fonte escolhida (ou 0), `pc` é criado com V e passa a ser a fonte escolhida; `FollowsSteam` é verdadeiro se essa fonte era `steam`. A base é V; mas, se `FollowsSteam` e a leitura da Steam é posterior a `StartedAt`, a base é V − `minutes`, porque a Steam pode já incluir este tempo.
   - c. Nos outros casos, a base mantém-se.
2. **Contar:** se há base, `pc` = maior entre `pc` e base + `minutes`, até ao máximo permitido.

Consequências: um reenvio não soma, a Steam e a app nunca contam o mesmo tempo, e em caso de dúvida conta-se a menos. Se depois escolheres `steam` à mão, a escolha é respeitada e `pc` continua a ser atualizado por trás.

**Steam:**
- Sempre que o servidor grava um valor da Steam (`SyncAsync`, `ChooseGameAsync`), um registo `pc` com `FollowsSteam` sobe para esse valor se for maior. Nunca desce. Um `pc` que veio de horas escritas à mão não muda.
- Na importação, `FollowsSteam` é verdadeiro quando o jogo traz `steamAppId`.
- Ao desligar a Steam, um `pc` com `FollowsSteam` fica só com a soma dos minutos das sessões, porque as horas da Steam são apagadas; sem sessões, desaparece. A base de cada sessão desses jogos passa a `pc` − minutos dela e `FollowsSteam` fica falso.

## 4. Site
- Página `/profile/pc`. A app abre-a com `#code=XXXX-XXXX`, que não chega ao servidor nem aos registos; a página tira-o do endereço logo que o lê. Também se pode escrever o código à mão.
- Mostra o nome do PC, o sistema e o código, com o aviso de só confirmar se acabaste de abrir a app nesse PC e o código for igual. Botões "Ligar este PC" e "Não ligar". Nunca confirma sozinha.
- Sem sessão: guarda o código em `sessionStorage` e pede para entrar. Depois de entrar, por qualquer forma (palavra-passe, Google, GitHub ou conta nova que entre logo), volta a esta página, sempre um caminho fixo. Uma sessão que expira tem o mesmo tratamento.
- Perfil: secção "Os teus PCs", só quando há pelo menos um. Nome, sistema, último uso e "Desligar", com confirmação que diz que os jogos e as horas ficam.
- Separador Horas: nome da fonte `pc`, "App do PC" e "PC app".
- PT e EN, tema claro e escuro, estados a carregar, vazio, erro e sucesso, com os componentes que já existem.
- Política de privacidade nas duas línguas: PCs ligados (nome, sistema, último uso), sessões (quando começaram e quanto duraram), títulos dos jogos instalados enviados ao IGDB para os reconhecer, sem dizer de quem são, e o que se apaga.

## 5. Dados
Uma migração que só acrescenta: `Devices`, `DevicePairings`, `PlaySessions` e a coluna `FollowsSteam` (falso por omissão). A anonimização da conta apaga os PCs e os pedidos aprovados por ela.

## Critérios de aceitação
Os critérios 88 a 97 da especificação, e ainda:
1. Um teste percorre todos os endpoints da aplicação e falha se um que não esteja na lista acima aceitar um PC.
2. Nenhuma chave ou código aparece em registos, respostas de listagem ou na base de dados em claro.
3. Dois envios da mesma sessão ao mesmo tempo, e a mesma sessão enviada várias vezes e fora de ordem, dão o mesmo resultado que um só.
4. O que existe não muda: fontes atuais, Steam, saves, conquistas e entrada no site.

**Validação:** suite do backend, testes e build do frontend, `npm audit --audit-level=high`, E2E e ensaio com uma cópia da base de dados do dono noutra porta.
**Paragem:** requisito novo, ambiguidade, dependência nova, ou falha depois da única ronda de correções.

## Precisões (23/12/2026, depois da revisão)

Prevalecem sobre o texto acima. Os critérios 88 a 97 não mudam.

1. **Horas: ponto de partida em vez de base por sessão.** Substitui as regras 1 e 2 da secção 3. `PlaySessions` fica só com jogo, `Key`, `StartedAt` e `Minutes`; o registo `pc` guarda `AnchorMinutes` e `AnchorAt`.
   - `pc` = `AnchorMinutes` + soma, em todas as sessões do jogo, do tempo jogado depois de `AnchorAt`. Se a sessão começou antes, desconta-se todo o tempo entre o começo e `AnchorAt`, arredondado para cima, até ao mínimo de 0. Sem `AnchorAt`, conta tudo. O resultado não depende da ordem de chegada.
   - **Criar `pc`** na primeira sessão: o ponto de partida é o valor e a data da fonte escolhida, ou 0 sem data. `pc` passa a ser a fonte escolhida. `FollowsSteam` é verdadeiro se a fonte escolhida era `steam`, ou se não havia nenhuma e o jogo tem número da Steam.
   - **Importar com `minutes`:** o ponto de partida é esse valor, na data da importação.
   - **Escrever horas, importar um ficheiro ou escolher `manual` ou `file`:** se `pc` existe, o ponto de partida passa logo a ser esse valor, na data do pedido, e `FollowsSteam` fica falso. A fonte escolhida continua a ser essa até uma sessão trazer minutos novos; nessa altura passa a `pc`.
   - **Leitura da Steam**, com `FollowsSteam`: só passa a ser o ponto de partida se for maior do que o valor atual de `pc`.
   - **Desligar a Steam:** o ponto de partida passa a 0 sem data. `FollowsSteam` continua verdadeiro, para as horas voltarem se a Steam for ligada outra vez. Sem sessões, `pc` é apagado.
   - Um envio que não traz sessão nova nem minutos novos não muda nada.
2. **Escrever ou escolher horas** faz o bloqueio do utilizador antes de ler o jogo, e a data é tirada depois do bloqueio.
3. **Erros internos** dão 500 a um PC, e não 403: a página de erro do servidor passa na verificação quando há mesmo uma exceção.
4. **PCs de antes de uma mudança de palavra-passe ou de email** são apagados na limpeza de hora a hora, como os que têm 90 dias sem uso.
5. **Conquistas da Steam sem conta ligada:** o número da Steam é guardado, mas as conquistas oficiais só aparecem e só contam para totais e medalhas de quem tem a conta ligada. Uma única consulta decide isto.
6. **Confirmação sem resposta:** se a ligação falhar ao confirmar e a tentativa seguinte disser que o código já não existe, a página diz que o PC pode já estar ligado e mostra o caminho para "Os teus PCs".
7. **Privacidade:** a política diz também que a app envia o número da Steam e as horas que o PC guarda, e que o número da Steam segue para o IGDB, também na importação da Steam que já existia.
8. **Diferença temporária aceite pelo dono (23/12/2026):** se a Steam for lida entre dois envios da app com um valor maior do que o de `pc` mas ainda sem o tempo todo, o site pode mostrar alguns minutos a menos. Nunca mostra a mais, e fica certo quando uma leitura da Steam já trouxer esse tempo. Também aceite: ligar outra conta Steam faz `pc` partir das horas dessa conta, se forem mais; e, depois de escrever horas e voltar à Steam, `pc` continua por trás a partir do número escrito.
