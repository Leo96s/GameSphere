# Leitor automático, PR 2A: ler o que os saves reais guardam

> Estado em 23/12/2026: concluído.

**Objetivo:** abrir saves reais que hoje ficam como "Leitor em falta": mais palavras, nível, melhores marcas, coleções, recomeços e JSON tolerante (Easy Save 3).
**Fica de fora:** Unreal (PR 2B), BinaryFormatter, NBT, saves cifrados, listas em XML e INI.

Continua a valer `2026-12-22-automatic-save-reader.md`, incluindo as precisões, salvo o que se muda aqui.

## Regras

### 1. Palavras novas
- `ever` e `alltime` são neutras e dizem que o valor é de sempre. `made` junta-se às ações de `money`, `coins`, `gold` e `experience`. `crafts` junta-se a `crafted`.
- Conceito novo `hands` (frequente): `hands` + `played`, ou `hands` com palavra de contagem (`totalHands`); `hands` sozinho é recusado.
- Conceito novo `rebirths` (raro): `rebirth(s)`, `prestige(s)`, `ascension(s)`, sós no plural ou com contagem, com `done` ou `completed`, e `prestigeLevel`. No singular, sozinhos, são recusados.
- `this`, `run` e `current` continuam desconhecidas: marcas e totais da partida atual não contam.

### 2. Prioridade
Para a mesma medida, vale primeiro o nome com `ever`, `alltime` ou `lifetime`; depois o normal; por fim o que hoje só conta sem total (`enemiesKilled`). Dentro do mesmo grau, valores diferentes continuam ambíguos e recusam a medida, sem descer ao grau seguinte.

### 3. Nível (`auto:level`)
- Nomes: `level`, `playerLevel`, `characterLevel`, `heroLevel`, `accountLevel`. Valor inteiro de 1 a 1000.
- Só na raiz ou quando todos os níveis de cima são contentores: `value`, `data`, `gameData`, `save`, `saveData`, `player`, `playerData`, `character`, `hero`, `profile`, `stats`. No XML, o elemento raiz não conta. Dentro de uma lista é sempre recusado.
- Dois níveis diferentes no save são ambíguos.

### 4. Melhores marcas (`auto:best:<coisa>`)
- `highest` ou `best`, ou então `max` com `reached`, `cleared`, `beaten`, `survived` ou `completed`. Essas ações são opcionais com `highest` e `best`.
- Coisas: `wave`, `round` (também `blind`), `floor`, `stage`, `level`, `score`, `combo` (também `streak`).
- Com valores diferentes no mesmo grau, vale o maior. Nunca alimentam um total. `maxWave` sozinho é um limite e é recusado. Os níveis de cima que recusam continuam a recusar.

### 5. Coleções (`auto:set:<coisa>`)
- Uma lista cujo nome tem uma ação (`unlocked`, `discovered`, `collected`, `visited`, `explored`, `found`, `completed`, `cleared`) e uma coisa: armas, objetos (`items`, `loot`), visuais (`skins`, `outfits`, `hats`, `cosmetics`), personagens (`characters`, `heroes`), níveis (`levels`, `stages`, `maps`), zonas (`areas`, `zones`, `regions`, `worlds`), locais (`locations`, `places`), receitas, habilidades (`abilities`, `skills`, `perks`, `powers`, `spells`), melhorias, cartas, colecionáveis (`collectibles`, `treasures`, `relics`, `wings`), troféus (`trophies`, `medals`), segredos, veículos (`vehicles`, `cars`, `ships`, `boats`), criaturas (`creatures`, `monsters`, `pets`) e documentos (`documents`, `books`, `notes`). Todas as palavras têm de ser conhecidas. `achievements` fica de fora, porque repetiria as da Steam.
- Conta: textos ou números sem repetidos; em listas de booleanos, os `true`; em listas de objetos, os `id` ou `name` diferentes, e se algum não tiver nenhum dos dois, a lista é recusada. Num objeto só com booleanos, os `true`. Listas misturadas ou com outras listas são recusadas. Uma lista vazia vale 0.
- Só o número sai do leitor. Nenhum texto da lista é guardado, registado ou devolvido.

### 6. JSON
- Um texto só com algarismos (até 13) conta como número. Isto muda a regra antiga de "entre aspas não conta", porque jogos Unity guardam assim os números grandes; o dicionário fechado continua a decidir. Outros textos não contam.
- **Easy Save 3:** num objeto cujo primeiro campo é `__type`, o campo `value` fica com o nome e a posição desse objeto (`{"kills":{"__type":"int","value":120}}` é `kills` = 120), também para listas.
- **JSON tolerante** (`LooseJsonFormat`), só quando o normal recusa: chaves sem aspas (identificadores e inteiros), vírgula final, comentários, `NaN` e `Infinity` (que não contam) e um objeto com um só texto sem chave (`{"11994460239"}`), que vale como esse texto. Tudo o resto que não feche corretamente é recusado por inteiro. Leitura iterativa, sem recursão, com os mesmos limites.
- Os dois leitores de JSON usam o mesmo código para transformar o conteúdo em números e listas.

### 7. Escalas, todas com metas fixas
- Nível: [5, 10, 15], [20, 30], [40, 50], [75], [100]. Sem única.
- Marcas de `wave`, `round`, `floor`, `stage` e `level`: as mesmas do nível. `combo`: [10, 25, 50], [75, 100], [150, 200], [300], [500]. `score`: [100, 1000, 10 000], [50 000, 100 000], [500 000, 1 000 000], [10 000 000], [100 000 000], [1 000 000 000].
- Coleções: [1, 3, 5], [10, 15], [25, 40]. Sem épica nem acima.
- Ordem no dicionário: percentagem, nível, marcas, totais (como hoje, conceitos novos no fim) e coleções.

### 8. Site
- `metricName` traduz `auto:level`, `auto:best:*` e `auto:set:*` em PT e EN, com nomes próprios: "Nível alcançado", "Melhor vaga", "Armas desbloqueadas". O teste de paridade cobre todas as chaves do servidor.

### 9. Releitura e limites
- `SaveReaderCatalog.Revision` passa a 6. Máximo de 40 medidas por jogo, com prioridade às que já existem. Os conjuntos guardados só ganham conquistas. Um valor que desce não tira conquistas ganhas.
- Mantêm-se os limites de memória, tempo, profundidade e número de valores. Os textos das listas contam como valores.

## Precisões (23/12/2026, depois da revisão)

Onde as regras chocavam, vale o mais seguro: uma medida errada é pior do que uma em falta. Estas precisões prevalecem sobre o texto acima.

1. **Nomes longos:** um nome acima do limite do dicionário é recusado antes de qualquer outra operação sobre ele. A recusa de um nível calcula-se uma vez por nome: quem herda o nome herda o resultado, em JSON e em XML, também com `value` repetido.
2. **Graus de uma medida**, do primeiro ao último: de sempre (`lifetime`, `ever`, `alltime`); de sempre só com `enemy`; normal; formas que este PR acrescentou a conceitos antigos (`crafts`, `made`), primeiro as de sempre (`totalMoneyMadeEver`); só sem total (`enemiesKilled`). Assim uma palavra nova nunca anula uma medida que já se lia. O grau conta também as palavras do nome de cima quando este completa o nome.
3. **Partida atual e marcas:** `run`, `runs` e `highest` passam a recusar tudo o que está por baixo, também totais. É uma exceção ao critério 6: esses totais eram de uma só partida ou de uma marca.
4. **Nível em XML:** a etiqueta tem de ser um contentor. Só nas etiquetas de estrutura (`dict`, `object`) é que decide a chave ou o atributo `name`. `<player name="Ana">` conta e `<enemy name="hero">` não. Uma raiz `array` é uma lista.
5. **Coleções de objetos:** um `id` ou `name` do próprio objeto vale antes do `value` do Easy Save. Sem nenhum dos dois, conta o `value`.
6. **JSON tolerante:** os bytes que a reescrita acrescenta contam para o limite de 32 MB.
7. **Texto de `auto:set:levels`:** "Níveis desbloqueados ou concluídos" e "Levels unlocked or completed".
8. **Limitações aceites:** uma marca dentro de uma lista de várias pessoas pode ser de outra; `{"kills":5,"totalKills":"9"}` e `{"lifetimeKills":9,"killsEver":8}` passam a ambíguos; listas diferentes da mesma coisa também.

## Critérios de aceitação
1. Cada dado novo dá a mesma medida em JSON, em JSON tolerante e embrulhado pelo Easy Save; os que não são listas também em XML e INI.
2. Marcas, nível e coleções nunca entram num total, e um total nunca vem de uma marca.
3. Níveis de outras pessoas ou dentro de listas, dados da partida atual, limites, definições e saldos não dão medidas.
4. As conquistas novas têm nomes em PT e EN, e uma segunda pessoa vê o mesmo conjunto sem save.
5. Ficheiros cortados, aleatórios ou hostis (JSON tolerante com milhões de chaves, comentários por fechar, profundidade) não dão erro e terminam em menos de 2 segundos.
6. Leitores próprios, horas, Steam e conquistas ganhas não mudam. Um save já lido pelo leitor automático dá pelo menos as mesmas medidas.
7. Um save inventado com a forma do Easy Save 3 (números entre aspas, chaves numéricas, `{"123"}`) dá abates, dinheiro, experiência, melhor vaga, nível e armas desbloqueadas.

## Ficheiros
`Features/Saves/Readers/Automatic/`: `CounterVocabulary`, `JsonFormat`, `LooseJsonFormat` (novo), o código comum aos dois, `ISaveFormat`, `XmlFormat`, `IniFormat`, `AutomaticReader`. `MetricLadders`, `SaveReaderCatalog`, `achievements.js`, `pt.js`, `en.js`, `docs/specs/game-library.md` (critérios no fim e "Alterações") e `docs/security/save-upload.md`. Sem dependências novas nem migração. Se `CounterVocabulary` ficar grande demais, separar marcas e coleções noutro ficheiro da mesma pasta.

## Validação
`dotnet test GameSphere_backend.Tests`; em `GameSphere_frontend`, `npx vitest run` e `npm run build`; `git diff --check`; ensaio com E2E numa cópia da base de dados; cópias dos saves do dono lidas só neste PC.

## Paragem
Requisito novo, falha depois da única ronda de correções, ou antes do commit e do PR.
