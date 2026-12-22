# Leitor automático de saves (PR 1: base e texto)

> Estado em 22/12/2026: concluído.

**Objetivo:** ler sozinho o save de um jogo sem leitor próprio, reconhecer contadores com nome claro e criar as conquistas do jogo uma única vez, partilhadas por todos.
**Fica de fora:** formatos binários de motores de jogo (PR 2), cifras fortes, SQLite, ZIP, saves acima de 8 MB, adivinhar números sem nome e a zona de contacto (PR próprio).

## Fluxo
`AutomaticReader` é o último leitor do catálogo e substitui o `JsonCounterReader`:
1. `SaveUnwrapper` tira até três camadas: gzip, zlib, Base64 (só se o ficheiro todo for Base64), UTF-16 (com ou sem BOM) e XOR de chave repetida de 1 a 16 bytes. No XOR, a chave é estimada numa amostra pequena e só vale se o resultado for interpretado por completo.
2. Um interpretador por formato (JSON, XML, INI e `nome=valor` ou `nome: valor`) devolve uma sequência de caminhos de nomes com um número.
   - XML: elementos, atributos, pares `name`/`value` e `<key>`/`<integer>` (plist).
   - JSON: objetos, listas e pares `name`/`value` (também `key`, `id` ou `stat` com `value`, `count` ou `amount`). Um número entre aspas no JSON não conta, como hoje.
3. `CounterVocabulary` transforma cada nome numa medida ou recusa-o.
4. Sai um `SaveReading("auto", null, medidas)`, ou `null` se não houver nenhuma.

## Dicionário
- O nome é dividido em palavras (camelCase, `_`, `-`, `.`, espaços), sem distinguir maiúsculas. **Todas** as palavras têm de ser conhecidas: ação ou objeto, qualificador ou palavra neutra (`total`, `count`, `num`, `number`, `amount`, `of`, `times`, `stat`, `stats`, `player`, `lifetime`, `overall`, `m`, `n`). Uma palavra desconhecida recusa o nome: assim `maxKills`, `killsRequired`, `sessionKills`, `killGoal` e `Leonor.kills` nunca contam como total.
- Se a folha for só um qualificador (`kills: { boss: 3 }`), junta-se o nome de cima. Nomes de cima desconhecidos que pareçam lista de jogadores ou de dados não são guardados em lado nenhum.
- Cerca de 60 conceitos, em inglês e com sinónimos no singular, plural e particípio (kill/kills/killed/defeated/slain). Áreas: combate (abates, abates por tipo de ataque, tiros, acertos, tiros na cabeça, bloqueios, esquivas, dano causado e sofrido), percurso (mortes, saltos, quedas, missões, capítulos, níveis e zonas concluídos, segredos, locais descobertos, vitórias, derrotas, partidas, corridas), recolha (objetos, moedas, gemas, baús, chaves, cartas, plantas, minérios), criação (fabricados, construídos, melhorados, plantados, colhidos, cozinhados, pescados), pessoas (conversas, trocas, amigos, presentes) e distância.
- Cerca de 25 qualificadores: boss, elite, enemy, zombie, monster, animal, dragon, robot, alien, human, player, melee, ranged, bow, sword, gun, magic, stealth, critical, perfect, rare, legendary, epic, secret, side e main. `daily` fica de fora, porque reinicia.
- **Dinheiro e recursos** só contam com uma palavra de acumulado (`collected`, `earned`, `gained`, `found`, `spent`). `coins` ou `gold` sozinhos são saldos.
- **Distância** só conta com unidade no nome (`meters`, `metres`, `km`, `kilometers`, `miles`, `cm`) e sai em quilómetros.
- **Percentagem:** nomes como `completionPercentage` ou `percentComplete`, com valor acima de 1 e até 100, dão a medida `completion`, que já existe. Entre 0 e 1 é ambíguo e fica de fora.
- **Tempo de jogo** fica de fora: todos os jogos já têm conquistas de horas, e contaria duas vezes.
- A mesma medida com valores diferentes no mesmo save é ambígua e fica de fora. Com valores iguais conta uma vez.
- Valores: de 0 a 1 000 000 000 000, arredondados para baixo. Negativos, NaN, infinito e booleanos ficam de fora.

## Medidas e escalas
- Abates, mortes e saltos sem qualificador mantêm as chaves atuais (`mobs`, `deaths`, `jumps`) e as suas escalas, para os conjuntos já guardados não mudarem.
- As outras usam `auto:<conceito>` ou `auto:<conceito>:<qualificador>`, até 40 caracteres (limite da coluna, sem migração), sempre por ordem fixa. Um nome com dois qualificadores é recusado.
- Escala por família do conceito, nunca pelo save: rara, normal, frequente e muito frequente. `boss`, `dragon`, `legendary` e `epic` usam a família abaixo. Todas as chaves possíveis entram em `MetricLadders.All`, para o trabalho de arranque as completar como às outras.
- Metas sugeridas (fácil, média, difícil, épica, lendária, única):
  - rara: [1, 3], [5, 10], [20, 35], [60], [120], [250]
  - normal: [5, 20, 50], [100, 200], [400, 700], [1200], [2500], [5000]
  - frequente: [25, 100, 300], [750, 1500], [3000, 6000], [12 000], [30 000], [75 000]
  - muito frequente: [100, 1000, 3000], [8000, 20 000], [50 000, 100 000], [250 000], [600 000], [1 500 000]
- **Máximo de 40 medidas de save por jogo** sem leitor próprio, no leitor e no conjunto partilhado. As medidas que já lá estão têm prioridade; as novas entram pela ordem do dicionário. Horas e Steam não contam. Jogos com leitor próprio não têm este limite.

## Site
- `metricName` compõe "Conceito (qualificador)" a partir de `counters.*` e `counterKinds.*`, em PT e EN, por exemplo "Abates (chefes)". Um teste garante que cada conceito e qualificador do servidor tem texto nas duas línguas.
- `readers.auto`: "leitura automática" / "automatic reading". `readers.json` fica, para saves antigos.

## Segurança
- Nada do save é executado nem desserializado para tipos. XML com DTD proibido e sem `XmlResolver`.
- Limites: 8 MB à entrada, 32 MB depois de descomprimir (somando as camadas), 64 níveis, 200 000 valores e 2 segundos. Ao passar um limite, o leitor devolve `null` e o save fica guardado.
- Nenhum nome do save sai do leitor: nem para a base de dados, nem para registos, nem para respostas. Só chaves do dicionário.
- Atualizar `docs/security/save-upload.md` (T3: camadas e limites; T10: dicionário fechado e máximo de 40; conjunto falso como risco aceite enquanto o site for privado).

## Ficheiros
- Novos em `GameSphere_backend/Features/Saves/Readers/Automatic/`: `AutomaticReader`, `SaveUnwrapper`, `RepeatedXor`, `CounterVocabulary` e um interpretador por formato com uma interface comum, para o PR 2 só acrescentar formatos.
- Alterados: `SaveReaderCatalog` (revisão 5), `SavesServiceCollectionExtensions`, `MetricLadders`, `AchievementService.GetOrCreateAsync` (máximo de 40), textos e `achievements.js` no frontend, especificação (critérios 10, 13 e novos a partir do 61, mais "Alterações").
- Removido: `JsonCounterReader`. Os seus testes continuam a valer para o leitor novo.
- Sem dependências novas e sem migração.

## Critérios de aceitação
1. O mesmo conteúdo inventado dá as mesmas medidas em JSON, XML e INI, e dentro de cada camada (gzip, zlib, Base64, UTF-16, XOR com chaves de 1, 8 e 16 bytes), incluindo duas camadas juntas.
2. Um save com 10 contadores conhecidos cria conquistas para os 10, com nomes em PT e EN.
3. Uma segunda pessoa que adicione o mesmo título, sem save, vê o mesmo conjunto por ganhar. Um segundo save não sorteia nada de novo; um dado novo só acrescenta.
4. Nomes desconhecidos, saldos, limites, objetivos, valores ambíguos e tempo de jogo não dão medidas. Um nome de pessoa no save não aparece na base de dados, nas respostas nem nos registos.
5. Ficheiros cortados, aleatórios, cifrados, com DTD, com bomba de descompressão, com camadas a mais ou com milhões de valores não dão erro, terminam em menos de 2 segundos e ficam como "leitor em falta".
6. Dave the Diver, Minecraft e Red Dead Redemption 2 dão os mesmos resultados de antes, e os seus saves nunca são lidos pelo leitor automático quando o leitor próprio os reconhece.
7. Os saves guardados sem leitor são relidos uma vez no arranque. Horas, Steam e conquistas já ganhas não mudam.
8. Um jogo sem leitor próprio nunca passa de 40 medidas de save, mesmo com envios simultâneos.

## Precisões depois da revisão (22/12/2026)
Não mudam os critérios; fecham regras que estavam em aberto. Onde contradigam o texto acima, valem estas.
1. **Nomes de cima que recusam (critério 4).** Uma lista fechada de palavras em qualquer nível acima da folha (incluindo o nome do elemento XML e a secção do INI) recusa o contador: máximos e mínimos (`max`, `maximum`, `min`, `minimum`, `limit`, `limits`, `cap`), objetivos (`goal`, `goals`, `target`, `targets`, `required`, `requirement`, `requirements`, `objective`, `objectives`), períodos (`session`, `daily`, `weekly`, `monthly`, `today`, `current`, `last`, `best`, `record`, `records`, `average`), definições (`setting`, `settings`, `config`, `options`, `control`, `controls`, `binding`, `bindings`, `keybindings`, `input`, `keyboard`) e preços (`price`, `prices`, `cost`, `costs`, `reward`, `rewards`). Outros nomes de cima desconhecidos continuam a ser ignorados.
2. **Singular.** Um verbo ou objeto no singular só conta com uma palavra de contagem (`total`, `count`, `num`, `number`, `amount`, `times`) ou um qualificador. Sozinho (`jump`, `dodge`, `trade`) é recusado.
3. **Quem morreu.** `times` ou `player` com `killed`, `defeated` ou `slain` é ambíguo e é recusado; `playersKilled` continua a ser abates de jogadores. `defeats` com um qualificador de inimigo é recusado.
4. **Nomes colados.** Todos os nomes que o `JsonCounterReader` aceitava continuam aceites, colados ou em maiúsculas (`totalkills`, `KILLCOUNT`).
5. **XOR.** Um candidato só ganha se der pelo menos uma medida; senão, continua-se a procurar. É validado numa amostra antes de se decifrar tudo. XOR por fora de Base64, UTF-16, gzip ou zlib fica de fora: sobra "leitor em falta", sem erro.
6. **Máximo de 40.** O leitor devolve todas as medidas. O corte faz-se num só sítio, que conhece o conjunto do jogo: primeiro as que já lá estão, depois as novas pela ordem do dicionário.
7. **Releitura.** Se a leitura nova não der nada e o save já tiver medidas, ficam o leitor e as medidas anteriores e regista-se a revisão.
8. **Pares.** Com mais de um valor, vale `value`, depois `count`, depois `amount`, igual em JSON e XML, seja qual for a ordem.
9. **Memória e tempo.** Os 32 MB contam os bytes produzidos por todas as camadas aceites. O XML é lido por um leitor de texto que verifica o prazo em cada bloco e trava elementos com atributos a mais. No máximo duas leituras automáticas ao mesmo tempo; o prazo só começa depois da espera.
10. **Testes.** O prazo é configurável por quem constrói o leitor; os testes funcionais usam um prazo largo e só os de tempo usam o real.

### Ronda extra, aprovada pelo dono em 22/12/2026
11. **Contadores de outras pessoas.** À lista da regra 1 juntam-se `friend`, `friends`, `party`, `team`, `teams`, `teammate`, `teammates`, `ally`, `allies`, `guild`, `clan`, `squad`, `leaderboard`, `leaderboards`, `ranking`, `rankings`, `scoreboard`, `highscore`, `highscores`, `rival`, `rivals`, `opponent` e `opponents`. Só recusam como nome de cima: `friends: 3` continua a contar amigos. Uma lista com outro nome ainda pode contar; é uma limitação conhecida.
12. **Um só grupo de abates.** Abates com o qualificador `enemy` são a medida `mobs`; `auto:kills:enemy` deixa de existir. Se o save tiver os dois com valores diferentes, vale o total sem qualificador.
13. **Teste do corte.** O teste do leitor espera todas as medidas, pela ordem do dicionário; o máximo de 40 é verificado no serviço.

## Validação
`dotnet test GameSphere_backend.Tests`; em `GameSphere_frontend`, `npx vitest run` e `npm run build`; `git diff --check`; ensaio com E2E numa cópia da base de dados. Os testes de tempo vão para a coleção `TimedTests`.

## Paragem
Requisito novo, falha depois da única ronda de correções, ou antes do commit e do PR.
