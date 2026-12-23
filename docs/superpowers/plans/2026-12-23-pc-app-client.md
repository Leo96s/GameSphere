# App para PC, PR 2: a app

> Estado em 23/12/2026: aprovado pelo dono e implementado.

**Objetivo:** uma app para Windows e Linux que se liga à conta, encontra os jogos instalados em todos os discos, junta-os à biblioteca e fica na bandeja, em português e inglês.
**Fica de fora:** detetar o jogo aberto, horas ao jogar, saves, fila de sessões e avisos (PR 3); cópias completas, zona de contacto, arranque com o sistema e pacotes (PR 4). A app não mostra nada disto como se já existisse.

Critérios 98 a 107 em `docs/specs/game-library.md`; riscos A1 a A9 em `docs/security/pc-app.md`. O desenho aprovado está em `.design/previews/gamesphere/` (`views-pc.js`, `views-later.js`, `styles.css`). O servidor é o do PR 1 (`2026-12-23-pc-app-server.md`).

## Projeto
- `GameSphere_desktop/` (net10.0, um só executável) e `GameSphere_desktop.Tests/`. Pastas: `Discovery/`, `Sync/`, `Storage/`, `Localization/`, `ViewModels/`, `Views/`, `Assets/`.
- Dependências, todas MIT, com versões exatas e ficheiro de bloqueio: `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Simple` 12.2.2, `Tmds.DBus.Protocol` 0.94.1 (já vem com a Avalonia; usada para o porta-chaves do Linux), `System.Security.Cryptography.ProtectedData` 10.0.16 (Windows). Testes: `Avalonia.Headless.XUnit` 12.2.2, `xunit.v3` 3.2.2, `Microsoft.NET.Test.Sdk` 18.8.1. Mais nenhuma sem perguntar.
- MVVM com `INotifyPropertyChanged` próprio e bindings compilados. Sem contentor de dependências: tudo é montado em `App.axaml.cs`.
- O relógio (`TimeProvider`), o `HttpMessageHandler`, a pasta de dados, os discos e a abertura do navegador entram pelo construtor, para os testes não tocarem na máquina.

## 1. Descoberta (`Discovery/`)
Só lê ficheiros. Nunca abre jogos, segue ligações para fora do disco, escreve ou lê saves. Um ficheiro em falta, sem permissão, corrompido ou grande demais nunca para a procura: salta-se essa entrada e regista-se o tipo do erro.

```csharp
public enum GameStore { Steam, Epic, Gog, Ea, Ubisoft, Riot, Rockstar, Xbox, Heroic, Folder }
public sealed record FoundGame(string Title, GameStore Store, string Path, int? SteamAppId, int? Minutes, bool NeedsConfirmation);
public sealed record SearchPlace(string Root, PlaceKind Kind);   // Home, System, Disk, Folder
public interface IPlaces { IReadOnlyList<SearchPlace> Current(); }
public interface IGameSource { IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken); }
public sealed record SearchProgress(SearchPlace Place, bool Done, IReadOnlyList<FoundGame> Games);
public sealed record SearchResult(IReadOnlyList<FoundGame> Games, IReadOnlyList<string> LeftOut);
public sealed class GameFinder { Task<SearchResult> FindAsync(IReadOnlyList<SearchPlace> places, IProgress<SearchProgress>? progress, CancellationToken cancellationToken); }
```

- **Sítios:** no Windows, todas as unidades fixas e amovíveis prontas (nunca de rede). No Linux, a pasta pessoal e os discos montados com sistema de ficheiros real (`ext4`, `btrfs`, `xfs`, `ntfs`, `ntfs3`, `fuseblk`, `vfat`, `exfat`, `f2fs`), sem os do sistema (`/`, `/boot`, `/efi`, `/var`, `/usr`, `/nix`, `/snap`, `/home`). Um disco do Windows montado no Linux é lido como disco do Windows.
- **Steam:** instalações nativa, Flatpak e do Windows (também nos discos montados), `libraryfolders.vdf`, e qualquer pasta de primeiro nível de um disco com `steamapps`. Cada `appmanifest_*.acf` completo (`StateFlags` com o bit 4) e cuja pasta `common/<installdir>` existe. O tipo vem de `appcache/appinfo.vdf` (versões 28 e 29): entram `game`, `demo` e `beta`, sem distinguir maiúsculas; o resto vai para `LeftOut`. Sem esse dado, ficam de fora os nomes `Proton*`, `Steam Linux Runtime*`, `Steamworks Common*` e `Wallpaper Engine`.
- **Horas da Steam:** `Playtime` (minutos) de `userdata/<conta>/config/localconfig.vdf`, só da conta marcada como mais recente em `config/loginusers.vdf`; sem se saber qual, só se houver uma única conta. Entre instalações, o maior. 0 ou em falta é nulo.
- **Jogos juntados à Steam à mão:** `shortcuts.vdf` da mesma conta: nome e executável, que tem de existir. Sem número da Steam; pedem sempre confirmação.
- **Epic:** `ProgramData/Epic/EpicGamesLauncher/Data/Manifests/*.item`, só com `games` em `AppCategories`, `bIsIncompleteInstall` falso e sem ser conteúdo de outro jogo (`MainGameAppName` vazio ou igual a `AppName`). No Linux, a letra da unidade procura-se nos discos ligados: vale a pasta que existir. Se existir em mais de um, usa-se o disco do próprio manifesto e, se não for nenhum desses, salta-se.
- **Heroic** (nativo e Flatpak): `legendaryConfig/legendary/installed.json`, `gog_store/installed.json`, `nile_config/nile/installed.json` e `sideload_apps/library.json`, com títulos de `store_cache/*_library.json` quando o primeiro não os tem. Horas: `store/timestamp.json`, `totalPlayed` em minutos. Sem conteúdos extra (`is_dlc`).
- **GOG:** `goggame-*.info` nas pastas de primeiro nível de `GOG Games` e `Program Files (x86)/GOG Galaxy/Games`; conta quando `gameId` é igual a `rootGameId`. No Windows, também o registo.
- **Xbox:** pastas de primeiro nível de `XboxGames` com `Content/MicrosoftGame.Config` (sem distinguir maiúsculas). Título de `ShellVisuals/@DefaultDisplayName`; se faltar ou começar por `ms-resource:`, o nome da pasta. `GameSave` e o que não tem esse ficheiro ficam de fora.
- **EA:** pastas de primeiro nível de `Program Files/EA Games` com `__Installer/installerdata.xml`; título do ficheiro ou, em falta, da pasta.
- **Ubisoft e Rockstar:** pastas de primeiro nível de `Ubisoft Game Launcher/games` e `Rockstar Games` (sem `Launcher` e `Social Club`), com pelo menos um executável até dois níveis. No Windows, também o registo.
- **Riot:** `ProgramData/Riot Games/Metadata/*/*.product_settings.yaml`, com `product_install_full_path` existente. Só os produtos `league_of_legends`, `valorant` e `bacon`, com os títulos `League of Legends`, `VALORANT` e `Legends of Runeterra`.
- **Pasta escolhida pela pessoa:** se for uma biblioteca de uma loja, é lida como tal. Senão, cada pasta de primeiro nível com um executável até três níveis é um jogo com o nome da pasta, que pede sempre confirmação; se só a própria pasta tiver executável, é ela.
- **Repetidos:** o mesmo caminho real, o mesmo número da Steam ou o mesmo título simplificado (só letras e números, sem acentos nem ™®©, em minúsculas) contam uma vez. Fica o que tem número da Steam, senão o primeiro; as horas são as maiores; só pede confirmação se todos pedirem.
- **Limites:** VDF, JSON, XML e YAML até 16 MB, `appinfo.vdf` até 512 MB lido em fluxo, 64 níveis, XML sem DTD, 2000 jogos. Títulos: sem caracteres de controlo, sem espaços nas pontas, de 1 a 200 caracteres.

## 2. Ligação e importação (`Sync/`, `Storage/`)

```csharp
public interface IKeyStore { Task<string?> ReadAsync(); Task SaveAsync(string key); Task DeleteAsync(); }   // KeyStoreException
public sealed class ServerAddress { static bool TryParse(string? text, out ServerAddress? address); Uri Uri; }
public sealed class GameSphereApi(HttpMessageHandler handler, ServerAddress address, Func<string?> key, TimeProvider clock);   // ApiException { Kind, Code, RetryAfter }
public enum ApiFailure { Offline, Unauthorized, Limited, Rejected, Server }
public sealed class Pairing { Task<PairingOutcome> RunAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken); }   // Linked, Expired, Limited
public sealed class LocalState { AppSettings Settings; IReadOnlyList<LocalGame> Games; void Save(); }
public enum LocalGameStatus { Waiting, InLibrary, ToConfirm, Skipped }
public sealed class LibraryImporter { Task<ImportSummary> RunAsync(CancellationToken cancellationToken); Task ConfirmAsync(IReadOnlyList<Choice> choices, CancellationToken cancellationToken); }
```

- **Endereço:** absoluto, sem utilizador, caminho, pesquisa ou fragmento. `https`, ou `http` só para `localhost`, `127.0.0.1` e `::1`. Por omissão `http://localhost:8080`. Só se muda com o PC desligado da conta.
- **Pedidos:** 15 s de limite, sem seguir redirecionamentos nem guardar cookies, respostas até 2 MB, `Authorization: Device <chave>` só para o endereço a que a chave pertence. Repetição só para falhas de ligação, 429, 502, 503 e 504, até 3 vezes, com espera crescente e `Retry-After`.
- **Ligar:** pede o código, confirma o formato `XXXX-XXXX`, abre `<endereço>/profile/pc#code=<código>` e pergunta pela chave no intervalo dado até 10 minutos. `pairing_pending` continua; `pairing_expired` acaba. O servidor não distingue recusado de expirado, por isso antes dos 10 minutos a app diz "O código já não é válido", e depois "O código expirou". Uma falha de rede a meio continua a tentar até ao fim do prazo. Se a chave não puder ser guardada, o PC é desligado no servidor (`DELETE /api/devices/current`) e a pessoa é avisada.
- **Chave:** no Windows, DPAPI do utilizador num ficheiro. No Linux, serviço de segredos por D-Bus (coleção por omissão, pedindo o desbloqueio); só se o serviço não existir, um ficheiro com permissões 0600 numa pasta 0700. A chave fica junto do endereço a que pertence. Nunca vai para registos, argumentos, mensagens de erro ou `LocalState`.
- **Estado local:** `state.json` em `LocalApplicationData/GameSphere` (`XDG_DATA_HOME` no Linux), escrito para um ficheiro temporário e trocado no fim. Corrompido: guarda-se ao lado como `state.json.bad` e começa-se de novo. Guarda jogos (título, loja, caminho, número da Steam, minutos, estado, `gameId`, capa, candidatos, se era novo), pastas escolhidas, idioma e endereço.
- **Importar:** junta o que foi encontrado ao estado, sem perder decisões. Os `Waiting` vão a `match` em grupos de 20. Entram sozinhos, por `import` em grupos de 50, os que já estão na biblioteca e os que têm `match` sem pedir confirmação. O resto passa a `ToConfirm`, com os candidatos (incluindo o `match`, em primeiro). O estado é gravado depois de cada grupo; repetir não repete nada.
- **Confirmar:** candidato escolhido, só o nome (sem `catalogId`), ou não juntar (`Skipped`, que não volta a aparecer, mas pode ser revisto nas definições).
- **Sem ligação ou servidor em falha:** ficam `Waiting` e a app tenta de novo sozinha, com espera de 1 a 15 minutos, enquanto estiver aberta.
- **401:** a chave é apagada, o estado fica e a app volta ao ecrã de ligação. Depois de ligar, os `InLibrary` voltam a `Waiting`, porque a conta pode ser outra; os `Skipped` ficam.
- **Nada desaparece:** um jogo que deixa de ser encontrado fica no estado, e a app nunca apaga nada no site.
- **Capas:** só de `https://images.igdb.com/`, até 2 MB, em cache na pasta de dados. Sem capa, o cartão com o título.

## 3. Servidor
`CatalogMatchDto` ganha `releaseYear` (inteiro ou nulo), para distinguir jogos com o mesmo nome. Mais nada muda no servidor.

## 4. Janela e bandeja (`Views/`, `ViewModels/`)
- Ecrãs e textos iguais ao desenho: ligar a conta (início, a pedir código, código, ligado, já não é válido ou expirou, sem ligação, limite de 10 PCs) e primeira importação (a procurar, resultado, por confirmar, vazio, sem ligação, disco desligado a meio). O texto da recusa segue a regra acima.
- "Por confirmar" diz porquê: há mais de um jogo com o nome, não reconhecemos o nome, ou veio de uma pasta ou atalho.
- **Janela principal:** separadores Jogos e Definições. Jogos: lista com estado (na biblioteca, por confirmar, por enviar) e detalhe com capa, loja, pasta, horas encontradas e "Ver no site". Definições: idioma, pastas extra (juntar e tirar), procurar outra vez, jogos que não quiseste juntar, endereço e "Desligar este PC", com confirmação.
- **Bandeja:** abrir a janela, procurar jogos, abrir o site, sair. Fechar a janela deixa a app na bandeja; se o sistema não tiver bandeja, minimiza. A primeira vez que fecha, a janela diz que a app continua na bandeja.
- **Uma só instância por utilizador:** abrir outra vez mostra a janela que já existe.
- **Discos ligados depois:** a lista de discos é vista de 15 em 15 segundos; um disco novo inicia uma procura só nele.
- Tema claro e escuro pelo sistema, cores do desenho em recursos, tipo Archivo incluído na app (licença OFL). Teclado em tudo, foco visível, nomes para leitores de ecrã, animações paradas quando o sistema o pede (se for possível sabê-lo). Janela mínima de 480 × 560.
- Textos num só sítio, com um teste que falha se faltar uma chave numa língua. Idioma do sistema na primeira vez: português se começar por `pt`, senão inglês.

## 5. CI
Um job `Desktop tests` em `ubuntu-latest` e `windows-latest`: restaurar com o ficheiro de bloqueio, compilar sem avisos, testar e ver vulnerabilidades. Usa as mesmas ações, com as mesmas versões fixas por SHA, e a mesma condição do `pre_job`.

## Critérios de aceitação
Os critérios 98 a 107 da especificação, e ainda:
1. A chave não aparece em nenhum ficheiro da pasta de dados em claro (exceto no recurso sem serviço de segredos), em registos ou em mensagens.
2. Nenhum teste toca na conta, nos discos ou no porta-chaves reais.
3. Compila e passa os testes nos dois sistemas.
4. O site e o servidor continuam iguais, tirando `releaseYear`.

**Validação:** testes da app nos dois sistemas, suite do servidor, build sem avisos, `dotnet list package --vulnerable`, imagens de todos os ecrãs em claro, escuro, PT e EN, e ensaio neste PC contra um site temporário com uma cópia da base de dados do dono, só a ler os discos.
**Paragem:** requisito novo, ambiguidade, dependência nova, ou falha depois da única ronda de correções.

## Precisões (23/12/2026, depois da revisão)

Prevalecem sobre o texto acima. Os critérios 98 a 107 não mudam.

1. **Procura sempre completa.** As horas, o tipo dos programas e as listas da Epic e do Heroic podem estar noutro disco. Por isso um disco novo, uma pasta juntada ou "procurar outra vez" fazem sempre uma procura em todos os sítios.
2. **Discos ligados com a app fechada.** Depois de feita a primeira procura (dado guardado), a app volta a procurar sozinha pouco depois de abrir, sem mudar de ecrã.
3. **Caminho de um programa não identifica um jogo.** Nos atalhos da Steam e nos jogos juntados à mão no Heroic, o caminho é um executável que vários podem partilhar (por exemplo `flatpak`). Só o número da Steam e o título contam, tanto na procura como no estado guardado.
4. **Horas.** Valem as da última procura em que o jogo apareceu, mesmo que sejam menos ou nenhumas, para nunca ficarem as de outra conta da Steam. O que já está na biblioteca não é reenviado: horas descobertas depois escrevem-se no site.
5. **Chave ilegível.** Além de tentar de novo, a pessoa pode ligar o PC outra vez.
6. **Mudar o endereço** espera pelo fim de uma ligação em curso, mesmo cancelada, e não muda nada se ela tiver acabado ligada.
7. **Chave num ficheiro** de quando não havia serviço de segredos passa para o serviço logo que ele exista, e o ficheiro é apagado. Se a passagem falhar, continua a ser usada.
8. **Esperas** pedidas pelo servidor têm o teto de 15 minutos entre envios. O pedido de um código só é repetido se a ligação nunca chegou a ser feita, para não criar dois.
9. **Títulos do catálogo** com caracteres de controlo são limpos, sem recusar a resposta. Um título ou entrada inválidos nunca param a procura nem fazem perder outros jogos.
10. **Sem horas conhecidas**, o cartão diz "Sem horas neste PC", em vez de "0 h, por contar".
11. **Aviso da bandeja** aparece uma só vez, fechado de que forma for.
12. **Limite aceite:** cancelar no instante em que o servidor entrega a chave pode deixar um PC a mais na lista do site, que se desliga lá.
13. **Jogos com o mesmo nome (servidor, aprovado pelo dono a 23/12/2026).** Fichas diferentes do catálogo são jogos diferentes, mesmo com o nome igual. Se só o nome for conhecido e houver mais do que uma hipótese, a app pergunta. O segundo jogo entra com o ano no título, por exemplo "Prey (2017)", ou com um número se o ano não chegar.
