# App para PC, PR 3: segundo plano

> Estado em 24/12/2026: aprovado pelo dono, concluído.

**Objetivo:** com a app na bandeja, abrir e fechar um jogo atualiza sozinho horas, save e conquistas, uma só vez.
**Fica de fora:** cópias completas, contacto, arranque com o sistema, pacotes e Minecraft (PR 4); ler saves durante o jogo; envio para o telemóvel.

Critérios 108 a 117 em `docs/specs/game-library.md`; riscos B1 a B7 em `docs/security/pc-app.md`. O servidor das sessões é o do PR 1 (`2026-12-23-pc-app-server.md`) e a app é a do PR 2 (`2026-12-23-pc-app-client.md`), cujas regras continuam a valer: sem dependências novas, tudo o que toca na máquina entra pelo construtor, sem avisos de compilação.

## Factos medidos num PC real
- Em Linux, a Steam abre cada jogo com `reaper SteamLaunch AppId=<número> -- ...`.
- Cada jogo do Windows aberto pela Steam em Linux tem uma pasta de utilizador só dele, em `compatdata/<número>/pfx/drive_c/users/steamuser`. A Steam Cloud tem outra, `userdata/<conta>/<número>/remote`.
- Uma sessão muda até cerca de 1000 ficheiros. Depois de filtrar, há jogos com 1 save claro, outros com vários do mesmo jogo (posições, automático) e outros sem save nenhum. Escolher o mais recente ou o maior engana-se.

## 1. Jogo aberto (`Tracking/`)

```csharp
public sealed record RunningProgram(int Id, string? Path, IReadOnlyList<string> Arguments);   // Arguments só em Linux
public interface IRunningPrograms { IReadOnlyList<RunningProgram> Current(); }
public sealed class GameRecogniser { /* programas + jogos do estado -> jogos abertos */ }
public sealed class GameWatcher { /* de 5 em 5 s; diz que jogo abriu, continua e fechou */ }
```

- **O que lê:** caminho do programa e, em Linux, `cmdline`. Nunca memória, `environ`, janelas ou teclas. Em Windows só `PROCESS_QUERY_LIMITED_INFORMATION`. Um programa que não se deixa ver é saltado, sem registo repetido.
- **Reconhecer, por esta ordem:** (1) em Linux, argumento `AppId=<n>` a seguir a `SteamLaunch`; (2) programa dentro da pasta de um jogo, a mais específica, com ligações seguidas; (3) em Proton e Wine, o caminho do Windows nos argumentos: `Z:\` é `/`, e nas outras letras vale o jogo cuja pasta termina nesse caminho, se for um só; (4) num jogo com `IsProgram`, só o próprio executável, e nunca um partilhado: `flatpak`, `wine*`, `proton`, `python*`, `java*`, `sh`, `bash`, `steam`, `heroic`, `lutris`, `cmd`, `explorer`.
- **Não contam** como jogo aberto, pelo nome do programa: instaladores (`unins*`, `setup*`, `vcredist*`, `dxsetup`), falhas (`*crashhandler*`, `*crashreport*`, `crashpad*`) e launchers conhecidos dentro da pasta do jogo (`launcher*`, `*launcher`, `epicwebhelper`, `*webhelper`), exceto quando a regra 1 já reconheceu o jogo.
- Jogos `Skipped` não são seguidos. O mesmo jogo em dois programas é uma sessão. Dois jogos abertos têm duas sessões.
- **Começa** quando é visto; com a app aberta a meio, conta só a partir daí. **Acaba** quando não é visto há 15 s, com a hora da última vez.
- **Tempo:** soma dos intervalos entre observações, medidos com o relógio monótono do `TimeProvider`. Um intervalo acima de 30 s (PC suspenso) não conta. Os minutos são arredondados para baixo. Uma sessão com menos de 1 minuto não é guardada nem enviada, mas o save dela segue as mesmas regras.
- Em pausa (pela pessoa) nada é seguido; pausar acaba as sessões abertas.

## 2. Fila (`Sync/`)

```csharp
public sealed record PendingSession(Guid Key, Guid Game, DateTimeOffset StartedAt, int Minutes, int SentMinutes, bool IsOpen);
public sealed record PendingSave(Guid Id, Guid Game, string FileName, string Copy, string Hash, DateTimeOffset TakenAt);
public sealed class Outbox { /* outbox.json, como o LocalState */ }
public sealed class OutboxSender { Task<SendSummary> RunAsync(CancellationToken cancellationToken); }
```

- `Game` é sempre o `LocalGame.Id`; o `gameId` do site lê-se no momento de enviar. Jogo ainda por juntar: espera. Jogo passado a `Skipped`: os itens dele saem da fila.
- `outbox.json` escreve-se por troca de ficheiro, à parte do `state.json`. Corrompido: `outbox.json.bad` e recomeça.
- Minutos gravados a cada minuto; enviados de 5 em 5 e ao fechar, por `PUT /api/library/{gameId}/sessions/{key}`. Sai da fila quando está fechada e o servidor aceitou os minutos todos.
- Ao arrancar, as sessões que ficaram abertas fecham com os minutos gravados. Nada é estimado.
- **Falhas:** offline, 429 e 5xx param a ronda e repetem com a espera de 1 a 15 minutos que já existe. `session_invalid` tira a sessão; 404 `game_not_found` (jogo removido no site) tira os itens do jogo. Os dois ficam como problema visível. Um item recusado nunca bloqueia os outros. 401 segue o caminho que já existe. A recusa `session_invalid` aparece na lista, na ficha e no ecrã da fila retida ("Horas recusadas"), até uma sessão seguinte do jogo ser aceite.
- **Outra conta:** desligar o PC na app diz quantos itens faltam enviar e, ao confirmar, apaga a fila e as cópias. Desligado pelo site, a fila fica retida; depois de nova ligação, nada dela é enviado sem a pessoa responder "Enviar para esta conta" ou "Apagar". O que for criado depois da nova ligação segue normalmente. O ecrã da fila retida só diz que seguiu o que o servidor recebeu, e o que espera por o jogo estar na biblioteca é dito, com a ação para o juntar.
- As respostas (`unlocked` das sessões e dos saves) são juntas por sessão para o aviso.

## 3. Save (`Saves/`)

```csharp
public sealed record SaveFolder(string Path, bool IsExclusive);
public interface ISaveFolders { IReadOnlyList<SaveFolder> Of(LocalGame game); }
public sealed record SaveCandidate(string Path, long Bytes, DateTimeOffset ChangedAt, bool HasSign);
public sealed class FolderSnapshot;       // caminho, tamanho e data
public sealed class SaveFinder;           // antes + depois -> candidatos
public sealed record SaveChoice(SaveChoiceKind Kind, string? Path);   // File, None
public sealed class SaveKeeper;           // decide: enviar, perguntar ou nada
```

- **Pastas exclusivas:** a de utilizador em `compatdata/<número>` de qualquer biblioteca da Steam conhecida, `userdata/<conta>/<número>/remote` (conta como em `SteamSource`; na dúvida, nenhuma) e a de instalação.
- **Pastas partilhadas:** Documentos, `Documentos/My Games`, Jogos guardados, `AppData` (`Local`, `LocalLow`, `Roaming`); em Linux, `~/.local/share`, `~/.config` e `~/.<nome>`. Dentro delas só conta uma pasta, até dois níveis, cujo nome simplificado (`GameTitle`) seja igual ao do jogo ou ao da pasta de instalação, com 4 ou mais caracteres. Não é exclusiva.
- **Leitura:** sem seguir ligações nem sair da pasta, até 12 níveis e 20 000 ficheiros por jogo. Acima disso, esse jogo fica sem candidatos.
- **Antes e depois:** regista ao ver o jogo abrir. Ao fechar, espera até 10 s seguidos sem mudanças, no máximo 2 minutos; se não parar, não envia. Candidatos são os ficheiros novos ou com tamanho ou data diferentes. Sem registo de antes (a app reiniciou), não há candidatos. O registo corre à parte da observação dos programas: se o jogo fechar antes de ele acabar, nada é enviado sozinho, e pausar, desligar e fechar a app cancelam-no.
- **Filtros,** sem distinguir maiúsculas: Um candidato que não se consegue ler conta como possível, e com ele nada é enviado sozinho.
  - pastas: as que acabam em `cache`, as que começam por `shader`, `webview` ou `crashreport`, e log, crash, crashes, crashdumps, temp, tmp, cef, screenshot, telemetry, analytics, sentry, eossdk, dxvk, pipeline, thumbnail (também no plural), `Microsoft`, `Social Club/Launcher`, `Rockstar Games/Launcher`, `Ubisoft Game Launcher`, `KRLauncher`;
  - extensões: `.log .txt .tmp .temp .dmp .mdmp .ini .cfg .png .jpg .jpeg .gif .webp .html .lock .old .bak .backup .vdf .lnk .reg .exe .dll .so .pdf .zip .rar .7z`;
  - nomes: `settings*`, `config*`, `options*`, `preferences*`, `player.log`, `steam_autocloud.vdf`;
  - vazios, acima de 50 MB, e os que começam por uma assinatura recusada pelo servidor (`SaveFileInspector`).
- **Sinal de save:** extensão `.sav .save .savegame .savedata .sl2 .sl3 .es3 .ess .fos .rpgsave .rvdata2 .lsv`; nome com `save` em qualquer sítio (`SaveData.Nuts`, `autosave.dat`), mas não `unsaved`; pasta-mãe `saves`, `savegames`, `savedata` ou `save`; ou nomes conhecidos `SRDR*`, `SGTA*`, `USR-DATA`. A pasta "Saved Games" sozinha não é sinal.
- **Decisão ao fechar:**
  1. Escolha guardada `None`: nada.
  2. Escolha guardada de um ficheiro: vale o mesmo nome na mesma pasta, trocando cada sequência de algarismos do nome por outra; se mudou mais do que um, o mais recente. Contam também as pastas vizinhas de outras posições (aprovado pelo dono a 24/12/2026): mesma pasta-mãe, com o mesmo nome até ao primeiro algarismo, que tem de ter 3 ou mais caracteres (`SAVEFILE01`, `SAVEFILE0A`). Se nenhum mudou, nada é enviado nem perguntado. Se esse ficheiro mudou mas está ilegível ou passou o tamanho, não vai outro no lugar dele e a ficha diz porquê.
  3. Sem escolha: exatamente um candidato no total, com sinal, em pasta exclusiva: envia e guarda essa escolha.
  4. Sem escolha e com algum candidato com sinal: fica uma pergunta, com os que têm sinal primeiro e no máximo 20. Outra sessão antes da resposta substitui a pergunta, sem a repetir como aviso. Com uma pergunta por responder, nada é enviado sozinho.
  5. Resto: nada.
- **Resposta à pergunta ou escolha na ficha do jogo:** um candidato, outro ficheiro (qualquer sítio, com os mesmos limites de tamanho e tipo), ou "este jogo não guarda saves neste PC". Escolher um ficheiro envia-o logo.
- A escolha e o resumo SHA-256 do último save aceite ficam no `LocalGame`, com valores por omissão, para o `state.json` do PR 2 continuar a abrir. Depois de ligar a conta outra vez, o resumo é esquecido e a escolha fica.
- **Cópia para a fila:** em `saves-pending/` na pasta de dados (0700, ficheiros 0600), com nome aleatório. Se o ficheiro mudar enquanto é copiado, repete até 3 vezes. O resumo é calculado da cópia. Igual ao último enviado: não entra na fila. Só fica a última por enviar de cada jogo. A cópia é apagada quando é enviada, recusada ou substituída, e as que sobrarem sem dono são apagadas ao arrancar. A cópia é escrita sem bloquear o trabalho em segundo plano, e é apagada se deixar de ser precisa antes de entrar na fila.
- **Envio:** `POST /api/library/{gameId}/saves`, multipart, só com o nome do ficheiro, limite de 2 minutos. Só se repete logo se nunca chegou a ser enviado. Depois de uma resposta perdida, a ronda seguinte pede `GET .../saves` e, se a versão mais recente tiver o mesmo nome e tamanho e for posterior a `TakenAt`, dá-o por entregue. `save_other_game`, `save_type`, `save_empty`, `save_too_large` e `storage_full` tiram o save da fila e ficam como problema do jogo, com o motivo.

## 4. Servidor
Em `PlaySessionService`, quando uma sessão traz minutos novos, o jogo tem número da Steam e a pessoa tem a conta ligada: `SteamAchievementsDueAt` passa a agora ou, se foi lido há menos de 10 minutos, para 10 minutos depois dessa leitura (aprovado pelo dono a 24/12/2026: antes era saltado, e as conquistas do fim da sessão podiam demorar 12 horas). Uma leitura já marcada não é adiada. O leitor é acordado depois da transação, como em `InstalledGamesService`. Sem migração nem mudança de respostas.

## 5. Avisos e janela
Ecrãs aprovados pelo dono a 24/12/2026: `.design/previews/gamesphere/views-background.js`. Decidido com eles:
- Nenhum save vem escolhido na pergunta. Os que têm sinal estão primeiro.
- Com o jogo aberto, o save dele não se muda na janela; só depois de fechar.
- "Pausar" e "Retomar" também na janela, porque alguns Linux não têm bandeja.
- Estados a mais na lista: "Save recusado", com o motivo, e "Na biblioteca" para o que ainda não foi jogado com a app aberta.
- Em Jogos, uma só mensagem no topo, a mais urgente: sem ligação, fila de outra ligação, em pausa, saves por escolher.
- Em Windows, o aviso fecha sozinho ao fim de 10 s. O das conquistas e o do save nunca aparecem ao mesmo tempo: primeiro o do save.
- A ficha diz quando o save escolhido não mudou na última sessão.
- **Um aviso por sessão,** depois de fechar o jogo e de o servidor responder: quantas conquistas, XP e horas do jogo. Sem conquistas não há aviso. Uma pergunta nova sobre um save dá um aviso uma vez. Vários jogos vindos da fila dão um só, resumido. As horas do aviso são as que o site responde à sessão (`playTime.minutes`); sem elas, a frase não aparece.
- **Linux:** `org.freedesktop.Notifications` por `Tmds.DBus.Protocol`, com texto escapado. **Windows:** janela pequena da app, no canto, sem tirar o foco, que fecha sozinha. Se falhar, só se regista. Nunca com outro jogo ainda aberto: espera que feche. A app segue o aviso até o serviço o fechar e fecha-o ela quando um jogo abre ou passados 12 s.
- **Definições:** avisos ligados ou desligados. **Bandeja:** jogo a ser seguido, pausar ou retomar, e quantas perguntas há.
- **Jogos:** estados "A jogar agora", "Em fila", "Por escolher" e "Atualizado"; na ficha, última sessão, save escolhido, mudar a escolha e o motivo de uma recusa.
- PT e EN, claro e escuro, teclado e leitor de ecrã.

## 6. Privacidade
A política (`GameSphere_frontend/src/views/Privacy/policy.ts`) diz que a app vê que jogos estão abertos, envia quando começaram e quanto duraram, e envia o save escolhido ao fechar o jogo. Registos sem nomes de programas, caminhos ou conteúdo.

## Critérios de aceitação
Os critérios 108 a 117 da especificação, e ainda:
1. Nenhum teste vê programas, pastas ou avisos reais, nem espera tempo real.
2. Um `state.json` do PR 2 abre sem perder nada.
3. O que já existe na importação, no site e nos saves não muda.
4. Sem dependências novas, sem migração, sem avisos de compilação.

**Validação:** suites da app nos dois sistemas, do servidor e do site; ponta a ponta; ensaio com programas falsos contra um site temporário com cópia dos dados; no fim, teste com o dono: abrir um jogo, jogar e fechar.
**Paragem:** a app não ver `SteamLaunch AppId`, requisito novo, ambiguidade, dependência nova, ou falha depois da única ronda de correções.
