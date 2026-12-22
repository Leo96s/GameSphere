# Conquistas pelas estatísticas do Red Dead Redemption 2

> Estado em 22/12/2026: aprovado pelo dono. Concluído.

**Objetivo:** ler as estatísticas de dentro do save e criar conquistas que a Steam não tem. Um PR para a `dev`.
**Fica de fora:** Red Dead Online, consolas, estatísticas por espécie ou por arma, objetivos de missão, dinheiro e honra (sobem e descem, ou são fáceis de alterar com mods) e corrigir o botão "Carregar save".

## O que está provado (saves reais, em cópias)
- O interior tem duas tabelas de estatísticas, com identificador próprio: uma com um valor por estatística, outra com um valor por detalhe. Cada linha é nome (hash joaat), detalhe e valor. A percentagem da tabela é igual à do título.
- Os nomes vêm de listas públicas da comunidade. Os contadores escolhidos nunca descem de um save para o seguinte.
- Distâncias em metros e pesos em libras, em vírgula flutuante; o resto são inteiros.

## Medidas novas (28) e metas mais altas de cada dificuldade
Formato: fácil | média | difícil | épica | lendária | única. São sorteadas uma vez, entre 80 e 100% do valor, como nos outros jogos.
- Abates (KILLS): 10, 50, 150 | 300, 600 | 1000, 1500 | 2500 | 5000 | 10 000
- Tiros na cabeça (HEADSHOTS): 5, 25, 75 | 150, 300 | 500, 800 | 1500 | 3000 | 6000
- Tiros certeiros (HITS): 25, 100, 300 | 600, 1200 | 2000, 3000 | 5000 | 10 000 | 20 000
- Inimigos desarmados (DISARMS): 1, 5, 10 | 20, 35 | 50, 75 | 120 | 250 | 500
- Chapéus arrancados a tiro (HATSHOTS): 1, 10, 25 | 50, 80 | 120, 170 | 250 | 500 | 1000
- Execuções (EXECUTIONS): 1, 3 | 6, 10 | 15, 25 | 50 | 100 | 200
- Golpes corpo a corpo (UNARMED_PED_HITS): 10, 50, 120 | 250, 400 | 600, 900 | 1500 | 3000 | 6000
- Contra-ataques (MELEE_COUNTERS): 1, 5 | 10, 20 | 30, 50 | 80 | 160 | 300
- Armas arremessadas (THROWS): 1, 10, 25 | 50, 75 | 100, 150 | 250 | 500 | 1000
- Abate mais longínquo, em metros (FURTHEST_KILL): 20, 40 | 60, 80 | 100, 130 | 160 | 200 | 300
- Usos do Dead Eye (SPECIAL_ABILITY_ACTIVE_NUM): 10, 50, 150 | 300, 600 | 1000, 2000 | 3500 | 7000 | 15 000
- Pessoas laçadas (TIMES_LASSOED): 1, 3 | 7, 12 | 20, 30 | 50 | 100 | 200
- Pessoas amarradas (TIMES_HOGTIED): 1, 3 | 7, 12 | 20, 30 | 50 | 100 | 200
- Animais esfolados (SKINNED, soma): 1, 10, 30 | 75, 150 | 300, 600 | 1000 | 2000 | 5000
- Animais rastreados (TRACKED, soma): 1, 10, 25 | 50, 100 | 200, 350 | 600 | 1200 | 2500
- Peixes apanhados (FISH_CAUGHT): 1, 5, 10 | 20, 35 | 50, 80 | 120 | 250 | 500
- Quilos de peixe (TOTAL_LBS_OF_FISH_CAUGHT): 5, 20 | 50, 100 | 250, 500 | 1000 | 2000 | 4000
- Plantas colhidas (PICK, soma): 1, 10, 25 | 50, 100 | 175, 250 | 400 | 800 | 1600
- Objetos fabricados (MADE, soma): 1, 10, 20 | 35, 60 | 100, 175 | 300 | 600 | 1200
- Provisões consumidas (PROVISION_ITEMS_USED): 5, 20, 50 | 100, 175 | 275, 400 | 600 | 1200 | 2500
- Medicamentos usados (MEDICINE_ITEMS_USED): 5, 20, 50 | 80, 140 | 220, 320 | 500 | 1000 | 2000
- Quilómetros a cavalo (DIST, mount): 5, 25, 75 | 150, 300 | 450, 600 | 900 | 1800 | 4000
- Quilómetros a pé (DIST, walking + running + sprinting): 2, 10, 25 | 50, 90 | 140, 200 | 350 | 700 | 1500
- Corpos revistados (LOOTED, humans): 5, 25, 75 | 150, 300 | 450, 650 | 1000 | 2000 | 4000
- Emboscadas de bandos (GANG_AMBUSH_ENCOUNTERED): 1, 3 | 6, 10 | 15, 20 | 35 | 70 | 150
- Encontros únicos (UNIQUE_BEATS_COMPLETED): 5, 15 | 30, 45 | 60, 75 | 90
- Quedas sobrevividas (SURVIVED_FREEFALLS): 1, 5, 15 | 25, 45 | 70, 100 | 150 | 300 | 600
- Cabanas descobertas (SHACK_FOUND): 1, 3 | 5, 8 | 12 | 15

São 266 conquistas, além das 10 da percentagem. Medidas próprias deste jogo: não se misturam com as do Minecraft ou do Dave the Diver.

## Chave de cifra
- O interior está cifrado, e a chave é da Rockstar. Circula em ferramentas públicas, mas não entra no repositório, nos testes, nos registos nem nas notas.
- Fica numa variável privada do servidor, `RDR2_SAVE_KEY` (64 caracteres hexadecimais), no `.env`, vazia no `.env.example`.
- Sem chave, ou com chave errada, o leitor dá só a percentagem, como hoje. Uma chave mal escrita avisa no arranque, sem a revelar.
- Antes de abrir o site a outras pessoas, um jurista deve confirmar o uso da chave.

## Regras
- O save só dá estatísticas se tudo bater certo: assinatura `RSAV`, soma de verificação do bloco, cada tabela presente uma única vez e percentagem da tabela igual à do título. Se algo falhar, conta só a percentagem.
- Uma estatística em falta não cria conquistas. Um valor negativo, infinito ou absurdo é ignorado.
- Um save mais antigo não tira nada. As horas, a Steam e as conquistas da percentagem não mudam.
- Os saves já guardados são relidos no arranque. Se a chave só for posta mais tarde, são relidos no arranque seguinte.
- Só se guardam os números destas medidas.

## Ficheiros
Sem dependências novas (AES do .NET) e sem alterações à base de dados.
- Novos em `GameSphere_backend/Features/Saves/Readers/`: `RedDeadRedemption2Stats.cs` (abre o interior e encontra a tabela) e as opções da chave.
- Alterados: `RedDeadRedemption2Reader.cs`, `SaveMetricKeys.cs`, `SaveReaderCatalog.cs` (revisão 4), `SaveRereader.cs`, `MetricLadders.cs`, registo de serviços, `compose.prod.yml`, `.env.example`, `pt.js` e `en.js`, `docs/specs/game-library.md`.

## Critérios de aceitação
1. Um save inventado, cifrado com uma chave de teste inventada, dá os valores certos das 28 medidas e a percentagem.
2. Sem chave, com chave errada, com soma errada, tabela em falta, cortada ou repetida, dá só a percentagem, sem erro.
3. Um ficheiro hostil de 8 MB é tratado em menos de 1 segundo, sem exceção.
4. As conquistas são criadas uma vez e partilhadas. As dos outros jogos ficam iguais.
5. Um save guardado sem chave ganha as conquistas no primeiro arranque com chave, uma só vez.
6. A chave não aparece no repositório, nos registos nem nas respostas.
7. Todas as medidas têm nome em português e inglês.
8. Depois de alguém enviar o primeiro save, quem adicionar o jogo sem save vê logo as mesmas conquistas, por ganhar.

## Validação
- Testes do servidor e do site, build e testes de ponta a ponta.
- Cópias dos saves do dono: valores iguais aos da análise.
- Ensaio com uma cópia da base de dados: horas, Steam e percentagem iguais; só entram conquistas novas.
- No fim, o dono compara cinco números com o ecrã de estatísticas do jogo.

## Paragem
Paro e pergunto antes do commit e do PR, perante um requisito novo ou se algo falhar depois da única ronda de correções.
