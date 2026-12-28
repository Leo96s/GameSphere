# Horas da Epic, acerto das horas ao abrir a app e saves do Heroic

**Objetivo:** ligas a Epic na app do PC e as horas da tua conta passam a aparecer no GameSphere, sem escreveres nada à mão.
**Fica de fora:** EA e Ubisoft (plano próprio, depois de um teste com cada conta), login na Epic sem o Heroic, conquistas da Epic e escrever horas na Epic.
**Estado:** aprovado em 24/12/2026, com as três recomendações. Regra das sessões e do acerto definida pelo dono em 26/12/2026. Ecrãs e saves do Heroic aprovados em 26/12/2026. Por começar.
**Ordem:** um PR pequeno para a `dev`, antes do PR 5 da app.

## O que o teste mostrou (24/12/2026, só leitura)
- A Epic respondeu com a sessão que o Heroic já tem neste PC.
- O total da Epic inclui o tempo jogado fora deste PC, que o Heroic não conhece.
- A resposta traz só o total de cada jogo, sem datas. Alguns jogos podem vir sem nome conhecido no PC.
- A sessão do Heroic dura cerca de um dia e é ele que a renova. Se a app a renovasse, podia desligar-te do Heroic.

## Decisões aprovadas
1. **Usar só a sessão do Heroic neste PR?** Recomendo que sim: já está provado e não pede palavra-passe. Quem não tem o Heroic fica para o plano da EA e da Ubisoft, que também precisa de um ecrã de login.
2. **Somar as horas do Heroic às da Epic:** sim. Testado em 26/12/2026: depois de uma sessão pelo Heroic, o total da Epic não subiu. O Heroic também pode perder uma sessão, se for fechado com o jogo aberto.
3. **Trazer os outros jogos da Epic?** Recomendo uma lista com os que têm horas, para escolheres vários de uma vez, como na Steam. Nada entra sem escolheres.

## Como vai funcionar
- **Ligar:** nas Definições, "Ligar Epic". A app explica que usa a sessão do Heroic só para ler horas e pede confirmação.
- **App aberta:** é a própria app que deteta o jogo, conta a sessão e a regista, sem depender do Heroic, da Steam ou da Epic.
- **App fechada:** ao abrir, a app lê os totais da Steam, da Epic e do Heroic. Se a plataforma tiver mais horas do que o GameSphere, as horas do jogo sobem para esse total. Uma sessão que nenhuma plataforma registou perde-se, e a app não a inventa.
- **Quando lê:** ao ligar a conta, ao abrir a app, depois de fechares um jogo e quando carregas em "Atualizar". No máximo uma vez a cada 10 minutos.
- **Mostrar:** a fonte "Epic" aparece nas horas da ficha, na app e no site.
- **Contar:** o total da plataforma só faz subir as horas, nunca descer, e nunca se soma ao tempo que a app já contou. Na Epic, o total é o da Epic mais o do Heroic.
- **Limite da regra:** se a app já tiver contado mais do que a plataforma, uma sessão jogada noutro PC só aparece quando o total da plataforma passar o do GameSphere.
- **Horas escritas à mão ou de um ficheiro:** ficam como estão, até a pessoa escolher outra fonte.
- **Outras plataformas:** a GOG e a Amazon entram pelo total do Heroic. A EA e a Ubisoft seguem a mesma regra quando tiverem ligação.
- **Heroic 3:** passa a enviar o tempo à Epic. A partir dessa versão, a app deixa de somar os dois.
- **Se falhar:** ficam as últimas horas, com a data e o motivo. Com a sessão expirada, a app pede para abrires o Heroic.
- **Desligar:** a app deixa de ler, e as horas vindas da Epic saem, como na Steam.

## Saves dos jogos do Heroic (acrescentado em 26/12/2026)
- **Falta hoje:** em Linux, o Heroic corre cada jogo dentro de uma pasta que imita o Windows (o "prefixo"). A app não procura lá, por isso não encontra esses saves.
- **Como passa a ser:** a app lê na configuração do Heroic qual é a pasta de cada jogo e procura nas pastas da pessoa, dentro dela. Serve para Wine e Proton, e para jogos da Epic, GOG, Amazon e juntados à mão.
- **Pasta só de um jogo:** conta como a de um jogo da Steam. Se só um save mudou, segue sem perguntar.
- **Pasta partilhada por vários jogos:** a app só olha para as pastas com o nome do jogo e pergunta sempre antes de enviar.
- **Não depende da ligação à Epic:** só lê ficheiros locais e nunca altera a pasta do Heroic.
- **Fica de fora:** jogos instalados sem loja nem Heroic, porque nada diz onde está a pasta deles.

## Ficheiros
- `GameSphere_desktop/Stores/HeroicSession.cs`: lê a sessão do Heroic, sem a alterar.
- `GameSphere_desktop/Stores/EpicPlayTimeClient.cs`: pede as horas à Epic e valida a resposta.
- `GameSphere_desktop/Stores/StoreHoursSync.cs`: decide quando ler, junta ao jogo certo e envia.
- `GameSphere_desktop/Discovery/HeroicSource.cs` e `Sync/LocalGame.cs`: guardam o identificador do jogo na Epic.
- `GameSphere_desktop/Discovery/HeroicPrefixes.cs`: diz qual é a pasta de Windows de cada jogo do Heroic e se é só dele.
- `GameSphere_desktop/Saves/SaveFolders.cs`: junta essas pastas às que já procura.
- `GameSphere_desktop/ViewModels/` e `Views/`: ligação nas Definições e lista de jogos para importar.
- `GameSphere_backend/Features/StoreHours/`: um endpoint para a app enviar o total de um jogo.
- `GameSphere_backend/Features/Library/`: fonte nova `epic` e a regra da Steam alargada às outras lojas. Prevejo uma migração pequena, sem perda de dados.
- `GameSphere_frontend/`: nome da fonte "Epic", em PT e EN.
- Especificação, análise de riscos e política de privacidade no mesmo PR.

Não há dependências novas.

## Segurança
- A sessão da Epic nunca é guardada pela app, escrita em registos nem enviada ao GameSphere. É lida quando é precisa e só vai para o endereço da Epic, por HTTPS e sem seguir redirecionamentos.
- Só saem do PC os totais dos jogos que estão na biblioteca ou que escolheres.
- A chave do PC ganha dois direitos novos: enviar o total de horas de um jogo teu e pedir ao site que volte a ler a tua Steam.
- O servidor valida o dono do jogo, a fonte e o limite de minutos. O valor continua a vir do PC, por isso quem controla o PC pode falseá-lo, como já acontece com as horas escritas à mão.
- O acesso não é oficial: a Epic pode mudá-lo ou recusá-lo. A leitura fica isolada num ficheiro e a app funciona sem ela.

## Critérios de aceitação
1. Sem confirmares, a app não lê a sessão do Heroic nem contacta a Epic.
2. Com a Epic ligada, o Rocket League mostra o total da Epic somado ao do Heroic.
3. O mesmo tempo nunca conta duas vezes, com repetições, app reiniciada, ordem trocada ou Heroic 3.
4. Um total mais baixo ou uma falha da Epic nunca baixa as horas.
5. Com a app aberta, uma sessão é contada pela app, mesmo que o Heroic seja fechado a meio. Com a app fechada, ao abrir, as horas sobem para o total da plataforma, se for maior.
6. Horas escritas à mão ou de ficheiro não são substituídas pela leitura da Epic.
7. Importar vários jogos não repete os que já existem nem muda as horas deles. Um jogo sem nome conhecido não aparece.
8. A sessão não aparece em registos, ficheiros da app nem pedidos ao GameSphere, provado por teste.
9. Desligar retira as horas da Epic e mantém as sessões contadas pela app.
10. As conquistas de horas, o XP e o nível acompanham o novo total.
11. Ao fechar um jogo do Heroic, o save que mudou é encontrado na pasta desse jogo, com Wine e com Proton.
12. Numa pasta partilhada, o save de outro jogo nunca é enviado, e a app pergunta sempre.
13. Configuração do Heroic em falta, estragada ou a apontar para uma pasta que não existe não impede as outras procuras.

**Validação:** testes primeiro, com uma Epic falsa; todas as suites em Linux e Windows; ensaio num site temporário com uma cópia dos teus dados e uma leitura real; revisão independente e uma só ronda de correções.
**Paragem:** pergunto antes do commit, perante um requisito novo ou se a Epic recusar a leitura.

## Ordem de trabalho
1. A sessão real de Rocket League com a app aberta passa para os ajustes finais, por decisão do dono.
2. Ecrãs no artifact: feitos e aprovados em 26/12/2026 (vistas "Epic" do desenho).
3. Servidor, app e site, com testes primeiro.
4. Ensaio, revisão e PR.

## Depois
EA e Ubisoft, uma de cada vez. Antes de cada uma, um teste com a tua conta. A EA muda com frequência, e a Ubisoft só tem horas em alguns jogos.

## Para começar
`/agent-development-kit:cooking Implementar o plano docs/superpowers/plans/2026-12-24-epic-play-time.md, aprovado por mim com as recomendações, num PR para a dev`

## Alterações
- 26/12/2026: ecrãs aprovados; acrescentada a procura de saves nas pastas do Heroic (critérios 11 a 13); teste do Rocket League adiado para os ajustes finais.
