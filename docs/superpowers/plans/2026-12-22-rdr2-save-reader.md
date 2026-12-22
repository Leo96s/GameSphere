# Leitor de saves do Red Dead Redemption 2

> Estado em 22/12/2026: aprovado pelo dono. Concluído.

**Objetivo:** enviar um save do Red Dead Redemption 2 (PC) e ganhar conquistas pela percentagem do jogo. Um PR para a `dev`.
**Fica de fora:** capítulo, nome da missão, contadores de dentro do save (abates, animais, distâncias), saves de consola e mudar o estado do jogo sozinho.

## O que vi nos teus saves
- O título, que não está cifrado, traz a última missão, a percentagem e a data. Exemplo: "(Autosave) A Lanterna na Colina - II (42.0%)".
- **O capítulo não está lá**, ao contrário do que a especificação diz. Só dava para o deduzir com uma lista de todas as missões em cada língua do jogo: os teus saves já têm títulos em português e em inglês.
- **Recomendo deixar o capítulo de fora.** As conquistas oficiais da Steam já marcam o avanço na história.

## O que passa a acontecer
- O site reconhece o save pelo conteúdo, por isso funciona com o nome original (`SRDR30015`, sem extensão).
- Ao adicionar um jogo por save, propõe "Red Dead Redemption 2". Um save destes é recusado na ficha de outro jogo que já tenha leitor próprio.
- A ficha ganha o grupo "Percentagem do jogo", com 10 conquistas:
  - Fácil (50 XP cada): 10, 20 e 30%.
  - Média (100 XP cada): 40, 50 e 60%.
  - Difícil (250 XP cada): 70, 80 e 90%.
  - Épica (600 XP): 100%.
- As metas são fixas, sem sorteio. Com o sorteio atual, a de 100% podia sair como 80%.
- A percentagem é arredondada para baixo: 99,9% não ganha a de 100%.

**Exemplo:** Um save em 87,6% ganha 8 das 10 conquistas, ou seja, 950 XP.

## Regras
- Um save mais antigo não tira conquistas já ganhas.
- Se o título não tiver uma percentagem válida entre 0 e 100, o save fica guardado e marcado "leitor em falta". Nada é inventado.
- As horas, as conquistas da Steam e o XP já ganho no jogo não mudam.

## Segurança
- Só se leem os primeiros 272 bytes, com tamanhos verificados. O save nunca é decifrado, por isso a chave da Rockstar não é precisa nem entra no projeto.
- O nome da missão e o identificador do perfil não são guardados à parte nem registados.
- Os testes usam saves inventados. Os teus só servem para confirmar no fim, em cópias, e não entram no repositório.
- Um save pode ser editado para ganhar conquistas, como já acontece nos outros jogos. Reavalia-se com os perfis públicos.

## Ficheiros
Segue o padrão atual, um leitor por jogo. Sem dependências novas e sem alterações à base de dados.
- `GameSphere_backend/Features/Saves/Readers/RedDeadRedemption2Reader.cs` (novo): valida o cabeçalho e lê a percentagem.
- `SaveMetricKeys.cs` e `SaveReaderCatalog.cs`: medida nova e revisão 3, para reler os saves já guardados.
- `SavesServiceCollectionExtensions.cs`: regista o leitor antes dos formatos gerais.
- `Features/Achievements/MetricLadders.cs` e `AchievementGenerator.cs`: as 10 metas e a opção de metas fixas.
- `GameSphere_frontend/src/i18n/pt.js` e `en.js`: nomes do leitor e da medida, e a página inicial passa a dizer que lemos este jogo.
- `docs/specs/game-library.md`: corrige "capítulo e percentagem", junta os critérios abaixo e uma entrada em "Alterações".

## Passos
1. Testes que falham: leitor, metas fixas, envio de um save e textos.
2. Leitor, medida e metas.
3. Textos e especificação.
4. Testes independentes, revisão e no máximo uma ronda de correções.

## Critérios de aceitação
1. Um save com título em português ou inglês, manual ou automático, dá a percentagem certa.
2. Parênteses no nome da missão não enganam o leitor: conta a última percentagem do título.
3. Um ficheiro curto, cortado, com outro cabeçalho ou com percentagem inválida não dá erro nem conquistas.
4. As metas são exatamente 10, 20, 30, 40, 50, 60, 70, 80, 90 e 100, para todas as pessoas.
5. Um save em 87,6% ganha 8 conquistas e 950 XP. Um mais antigo, enviado depois, não muda nada.
6. Os leitores e as conquistas dos outros jogos dão os mesmos resultados de antes.
7. Um save deste jogo já guardado sem leitor é relido no arranque e ganha as conquistas.

## Validação
- Testes do servidor e do site, build e testes de ponta a ponta.
- Cópias de saves reais: a percentagem lida tem de ser igual à do título.
- Ensaio com uma cópia da tua base de dados: horas, conquistas da Steam e restantes conquistas iguais.

## Paragem
Paro e pergunto antes do commit e do PR, perante um requisito novo ou se algo falhar depois da ronda de correções.

## Limites conhecidos
- Só confirmei títulos em português e inglês. Noutras línguas, um formato diferente fica como "leitor em falta".
- 10 conquistas são poucas para um jogo deste tamanho. Para ter dezenas, como no Minecraft, é preciso descobrir o que mede cada contador do save, comparando-os com o ecrã de estatísticas do jogo. Seria um plano à parte, com capturas tuas e a decisão sobre a chave de cifra.
