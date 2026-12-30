# Modelação de ameaças: horas e conquistas da Steam

- Data: 21/12/2026; conquistas acrescentadas em 22/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 8, 9, 30 a 35, 39 e 40
- Estado: por aprovar

## O que estamos a construir

A pessoa liga a sua conta Steam e o servidor lê de lá as horas e as conquistas dos jogos que ela tem na biblioteca. As conquistas são lidas em segundo plano; nenhum pedido do browser espera por elas.

```mermaid
flowchart LR
  user[Browser] -->|1. pede a ligação| api[API]
  user -->|2. entra com a palavra-passe| login[Site da Steam]
  login -->|3. devolve uma resposta assinada| user
  user -->|4. entrega a resposta| api
  api -->|5. confirma a resposta| login
  api -->|6. lê os jogos, com a chave no cabeçalho| steam[API da Steam]
  api -->|7. em segundo plano, lê as conquistas| steam
  api --> db[(PostgreSQL)]
```

Fronteiras de confiança: browser e servidor; servidor e Steam; um utilizador e outro.

Pedidos de conquistas, todos a `https://api.steampowered.com` e com a chave só no cabeçalho: `GetSchemaForGame` (nomes, descrições e imagens, em português e em inglês), `GetGlobalAchievementPercentagesForApp` (raridade) e `GetPlayerAchievements` (as da pessoa, com o identificador dela no endereço).

Activos: chave da API da Steam, identificador Steam de cada pessoa, horas de jogo, conquistas e respetivas datas.

## Ameaças

| ID | Fluxo ou componente | STRIDE | Ameaça | Probabilidade | Impacto | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|---|---|
| S1 | Ligação | S | Alguém diz ser dono de uma conta Steam que não é sua | Alta | Médio | Mitigar | O identificador nunca é escrito à mão; vem numa resposta que a Steam confirma ao servidor | Testes com resposta alterada e com recusa da Steam |
| S2 | Ligação | S, T | Alguém faz outra pessoa ligar a conta Steam errada, com um endereço preparado | Média | Médio | Mitigar | O pedido leva um código cifrado com o utilizador, válido 15 minutos | Teste com a resposta de outro utilizador |
| S3 | Ligação | S | Uma resposta de outro site ou já usada é aceite | Média | Médio | Mitigar | Endereço da Steam fixo no código; campos assinados obrigatórios; a Steam só confirma cada resposta uma vez | Testes por campo. O uso único depende da Steam |
| S4 | API da Steam | I | A chave fica visível | Média | Alto | Mitigar | Chave só em variável de ambiente, enviada num cabeçalho e não no endereço; destino fixo, sem redirecionamentos; sem registo destes pedidos | Teste do cabeçalho e do endereço |
| S5 | Endereço de regresso | I | O identificador Steam fica nos registos ou no histórico do browser | Alta | Médio | Mitigar | O Nginx não regista esta página nem deixa o endereço seguir para outros pedidos; a página limpa-o antes de o usar | Teste E2E do cabeçalho; verificação dos registos em 21/12/2026 |
| S6 | API | I, T | Ver ou mudar as horas de outra pessoa | Alta | Alto | Mitigar | Todas as consultas filtram pelo utilizador da sessão; jogos alheios respondem 404 | Testes com dois utilizadores |
| S7 | API da Steam | D | A Steam falha, demora ou devolve dados enormes | Média | Médio | Mitigar | 8 s de limite, 16 MB por resposta, 20 pedidos por minuto e por conta; até 100 jogos por importação, e só os que a conta tem; as horas antigas ficam | Testes de falha, de perfil privado e de limites da importação |
| S8 | Conquistas | T | Alguém desbloqueia conquistas na Steam com um programa e ganha XP | Média | Baixo | Aceitar | Tudo é privado, por isso só muda o que a própria pessoa vê; rever com os perfis públicos | Não há |
| S9 | API | I | O texto de uma conquista escondida e por ganhar chega ao browser | Média | Baixo | Mitigar | O servidor devolve nome, descrição e imagem nulos até a pessoa a ganhar | Teste da ficha, com duas pessoas |
| S10 | API da Steam | D | Muitos pedidos de conquistas, ou um jogo que falha sempre | Média | Médio | Mitigar | 4 pedidos de cada vez às conquistas da pessoa; 100 fichas por ronda, e uma ronda cheia e sem erros num utilizador é seguida logo por outra; um jogo falhado espera 1 hora; o conjunto de cada jogo é partilhado e lido uma vez em 7 dias (ou passada 1 hora, se aparecer um nome desconhecido ou se a leitura anterior falhar); até 5000 conquistas por jogo. Uma atualização manual não volta a pedir um jogo lido ou tentado há menos de 10 minutos, salvo se as horas dele mudaram (um jogo cuja leitura semanal chegue dentro de 50 a 60 minutos também conta como recente, e é lido dentro dessa hora), e continua limitada pelos 20 pedidos por minuto | Testes de falha e de repetição |
| S11 | API da Steam | T, I | Textos ou endereços de imagem maliciosos vindos da Steam | Baixa | Médio | Mitigar | Textos sem caracteres nulos e cortados; da imagem guarda-se só o identificador de 40 caracteres hexadecimais e o endereço é montado com um prefixo fixo da Valve; SQL com parâmetros | Teste do endereço da imagem |
| S12 | Conquistas | T | A conta é desligada ou trocada enquanto a Steam responde | Baixa | Médio | Mitigar | Antes de cada grupo de 4 jogos e antes de gravar, sob o bloqueio do utilizador, confirmam-se a mesma conta Steam e o mesmo jogo na ficha. Escolher um jogo, atualizar e importar também só gravam se a conta ligada ainda for a que foi perguntada à Steam | Testes de desligar e trocar de conta durante o pedido |

### Listas oficiais sem conta ligada (30/12/2026)

A lista oficial de um jogo também é lida quando a app de um PC envia o registo dele, com a chave, a validade, os limites e os trincos já descritos. O pedido à Steam não leva dados da pessoa. Nada é enviado para a conta Steam. Cada ficha guarda se o jogo está na conta, decidido só pela lista lida da própria conta. Os riscos do envio estão na secção I da [app do PC](pc-app.md).

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? | Logs/analytics? | Exportar/apagar |
|---|---|---|---|---|---|---|---|
| Identificador Steam | Ler as horas e as conquistas | Contrato, a pedido da pessoa | Só o servidor; não é mostrado nem devolvido pela API | Até desligar, ou 30 dias após desativar a conta | Só para a Steam | Não | Apagado ao desligar |
| Horas da Steam | Mostrar o tempo jogado | Contrato | Só o dono | Igual | Não | Não | Apagadas ao desligar |
| Conquistas ganhas na Steam, com a data | Mostrar o progresso e dar XP | Contrato | Só o dono | Igual, ou até mudar o jogo da ficha ou remover o jogo | Não | Não | Apagadas ao desligar, ao mudar o jogo da ficha e ao remover o jogo |

Atualizar ou desligar a Steam pode dar ou retirar conquistas de horas, e o respetivo XP, porque as horas que contam mudam.

As imagens das conquistas são carregadas pelo browser diretamente de um servidor da Valve, que vê o endereço IP de quem abre a página; o pedido não leva o endereço da página de origem.

O conjunto de conquistas de cada jogo (nomes, descrições, imagens e raridade) é público e partilhado, sem dados de pessoas, e fica guardado mesmo depois de desligar.

As conquistas da pessoa são pedidas quando ela pede uma atualização (salvo as de um jogo lido ou tentado há menos de 10 minutos), quando junta ou escolhe um jogo, quando as horas do jogo mudam e uma vez por semana; uma falha repete-se de hora a hora. Os registos do servidor levam só o número interno do utilizador ou o número do jogo.

A lista completa de jogos é lida, mas só se guardam os que estão na biblioteca. As horas são lidas quando a pessoa pede, quando junta um jogo e cerca de duas vezes por dia, o que é dito antes de ligar.

DPIA necessária: não, pelas razões da [análise do envio de saves](save-upload.md).

## Limites conhecidos

- A Steam só mostra jogos e conquistas de perfis com "Detalhes dos jogos" público.
- O formato da resposta não está na documentação oficial. Foi confirmado em 21/12/2026 com uma chave e uma conta reais; um perfil que não mostra os jogos devolve uma resposta vazia.
- Os jogos de fora da Steam que a pessoa juntou à aplicação não vêm na API. Ficam para o `.exe` da fase 2.

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
