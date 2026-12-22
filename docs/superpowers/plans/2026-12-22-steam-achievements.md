# Conquistas oficiais da Steam

> Estado em 22/12/2026: concluído. Aprovado pelo dono, com a opção A de XP, e entregue em dois PRs: servidor (PR 17) e site.

**Objetivo:** cada jogo ligado à Steam mostra as conquistas oficiais; as já ganhas entram logo, com a data verdadeira, e as mais raras dão mais XP.
**Fica de fora:** aviso na hora em que se ganha uma conquista (fase do `.exe`), perfis públicos, leitor de Red Dead Redemption 2.

## O que se mediu em 22/12/2026, com a conta do dono
- 36 jogos ligados: 29 têm conquistas, 6 não têm e 1 (Lethal Company) deu erro do lado da Steam.
- 1768 conquistas no total, 768 já ganhas. Ler tudo demorou 5,4 s, com 4 pedidos de cada vez.
- As ganhas, por raridade: 202 fáceis, 319 médias, 208 difíceis e 39 épicas.

## Regras (contrato)
1. A dificuldade vem da percentagem de jogadores que a têm: 50% ou mais é fácil (50 XP), de 20% a 50% média (100 XP), de 5% a 20% difícil (250 XP), menos de 5% épica (600 XP).
2. A dificuldade fica fixa na primeira leitura do jogo, para o XP de ninguém mudar sozinho. O conjunto é lido uma vez e serve para todos; conquistas novas só se acrescentam.
3. As já ganhas entram logo na primeira leitura, com a data da Steam. A mesma conquista conta uma vez para o XP, mesmo com o jogo repetido.
4. Somam-se às conquistas de saves e de horas, e contam para o nível, para as medalhas e para o cartão do jogo.
5. Desligar a Steam, ou mudar o jogo ligado, apaga as conquistas que vieram de lá e o XP delas. A página avisa antes, também sobre as de horas.
6. Se a Steam falhar, ou o perfil for privado, fica tudo como estava. Um jogo com erro não para os outros.
7. Uma conquista escondida e por ganhar aparece como "Conquista escondida", sem nome nem descrição, também na resposta da API.
8. Nomes e descrições em português e inglês; se faltar um, usa-se o outro.
9. Cada pessoa só vê as suas.

## Decisão do dono: quanto XP
Escolhida a opção A. Antes desta entrega: 5500 XP (nível 12).

| Opção | XP que entra | Nível |
|---|---|---|
| A. Igual às outras: 50 / 100 / 250 / 600 | 117 400 | cerca de 67 |
| B. Cerca de metade: 20 / 50 / 100 / 250 | 50 540 | cerca de 44 |

Recomendo a A: uma só regra, e a mesma dificuldade vale o mesmo em todo o lado. O custo é um salto grande de nível no primeiro dia.

## Como se faz
- **Pedidos à Steam (`Features/Steam/SteamClient`), só os que estão na documentação oficial:** `GetSchemaForGame` (nomes, descrições e imagens, um pedido por língua), `GetGlobalAchievementPercentagesForApp` (raridade) e `GetPlayerAchievements` (as da pessoa). Os dois primeiros são lidos uma vez por semana por jogo e servem para todos.
- **`SteamAchievements` (novo):** guarda o conjunto do jogo e as ganhas da pessoa, dentro do bloqueio do utilizador. Os pedidos à Steam fazem-se antes de abrir a transação.
- **`SteamAchievementsWorker` (novo):** lê em segundo plano, 4 pedidos de cada vez, para a página não ficar à espera. Só volta a ler um jogo quando as horas dele mudam, uma vez por semana, ou quando a pessoa pede.
- **Base de dados:** reutiliza `GameAchievements` e `EarnedAchievements`, com a chave `steam:{número}`. Uma tabela nova, `SteamAchievements`, guarda nome, descrição, imagem, raridade e se é escondida. `LibraryEntries` ganha a data da próxima leitura, e uma tabela pequena, `SteamGames`, a data em que o conjunto de cada jogo foi lido. A migração só acrescenta e tem caminho de volta.
- **Site:** na ficha do jogo, um grupo "Conquistas da Steam" com imagem, nome, descrição, raridade e XP, e os filtros que já existem. As recentes mostram o nome. O texto da ligação à Steam e o aviso ao desligar mudam.
- **Segurança e privacidade:** a chave continua só no cabeçalho; destinos fixos; textos limpos e cortados; o identificador da imagem só com letras e números. As imagens vêm de um servidor da Valve, que vê o endereço IP de quem abre a ficha. Atualizam-se a política de privacidade, `docs/security/steam.md` e a especificação.
- **Sem dependências novas.**

## Notas técnicas, confirmadas com a Steam em 22/12/2026
- Sem conquistas: o esquema vem vazio, a raridade responde 403 e as da pessoa 400. Perfil privado: 403 com "Profile is not public". Lethal Company: 500 nas da pessoa. Nada disto pode parar os outros jogos.
- O esquema não traz a descrição das escondidas.
- `SaveRereader` apaga todas as conquistas do jogo menos as de horas: tem de deixar também as da Steam.
- As imagens vêm de `shared.akamai.steamstatic.com`: o servidor que o esquema indica respondeu 404 a 193 das 3010 imagens dos jogos do dono, quase todas de conquistas mais recentes.
- Uma conquista sem raridade conhecida espera pela leitura seguinte, em vez de ficar épica para sempre.

## Dois PRs para a `dev`
1. **Servidor:** pedidos, conjunto, leitura em segundo plano, XP, migração e os textos que dizem o que se lê da Steam.
2. **Site:** ficha do jogo, recentes, perfil e avisos. O teu site local só muda depois deste. Inclui dois pontos aprovados pelo dono em 22/12/2026, vindos da revisão do PR 1:
   - "Atualizar agora" não volta a pedir as conquistas de um jogo lido ou tentado há menos de 10 minutos, salvo se as horas dele mudaram.
   - Se a conta Steam for desligada ou trocada enquanto a Steam responde, não se grava nada da conta anterior (escolher jogo, atualizar e importar).

## Validação
- Primeiro testes que falham: limites de 5%, 20% e 50%, jogo sem conquistas, erro num só jogo, perfil privado, conquista nova, desligar, trocar de jogo, jogo repetido, duas pessoas, leitura repetida sem mudar nada, chave fora dos endereços.
- `dotnet test`, `npm test`, `npm run build`, ponta a ponta em Docker e ecrãs em PT e EN, claro e escuro, largo e estreito.
- No fim, os totais do teu site têm de bater certo com os da Steam: 768 ganhas, mais as que ganhares entretanto.
- Uma revisão independente e uma só ronda de correções por PR.

**Paro e pergunto** antes de cada commit e PR, e se surgir um requisito novo ou uma falha depois da ronda de correções.

## Riscos
- **Conquistas falsas:** há programas que desbloqueiam conquistas na Steam. Aceita-se enquanto tudo for privado; rever com os perfis públicos.
- **Programas que não são jogos:** o Wallpaper Engine tem 17 conquistas e conta como os outros. Quem não quiser, retira-o da biblioteca.
- **Repetidas entre fontes:** no Dave the Diver, uma conquista do save e uma da Steam podem premiar a mesma coisa. Contam as duas.
