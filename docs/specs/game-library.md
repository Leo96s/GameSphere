# Biblioteca de jogos e conquistas

- Estado: aprovada
- Data: 21/12/2026
- Autor: Leonardo Silva

## Problema

Quem joga em várias plataformas não tem um sítio único para guardar saves, horas e progresso, nem uma forma de ver o seu nível subir com o que conquista em cada jogo.

## Utilizadores

Jogadores que gostam de desafios e de acompanhar o progresso dos jogos que já jogaram ou estão a jogar.

## Objectivos

- Biblioteca com saves, horas e ficha de cada jogo.
- Conquistas por jogo, medalhas gerais, XP e nível.
- Manter o login e o perfil existentes.
- Leitores próprios para Dave the Diver, Minecraft e Red Dead Redemption 2.

## Não-objectivos

- Fases seguintes, cada uma com a sua especificação: (2) aplicação `.exe` em segundo plano com conquistas na hora, (3) app móvel, (4) perfis públicos e chat.
- Fora do produto: downloads, venda ou execução de jogos, edição de saves e quizzes.

## Critérios de aceitação

### Biblioteca

1. Quando o utilizador envia um save, o sistema deve identificar o jogo ou pedir que o escolha.
2. Quando o jogo é confirmado, o sistema deve criar a ficha com capa, descrição, géneros e data de lançamento.
3. Se o catálogo externo falhar, então o sistema deve guardar o save e permitir preencher a ficha à mão.
4. Quando chega um save novo do mesmo jogo, o sistema deve manter as versões anteriores.
5. O sistema deve permitir ao dono descarregar e apagar os seus saves.
6. Se outro utilizador pedir um save alheio, então o sistema deve recusar.
7. Se o ficheiro exceder o limite ou for inválido, então o sistema deve rejeitá-lo com o motivo.
20. Quando o dono remove um jogo e confirma, o sistema deve apagar esse jogo com os seus saves e horas.

### Horas

8. O sistema deve aceitar horas por formulário, ficheiro JSON/CSV e conta Steam.
9. Se duas fontes divergirem, então o sistema deve mostrar ambas e usar a que o utilizador escolher, sem as somar.

### Leitura do save

10. O sistema deve tentar, por ordem: leitor do jogo, formatos conhecidos (JSON, Unreal), conquistas da Steam e horas jogadas.
11. O sistema deve mostrar de que fonte veio cada progresso.
12. Se nenhum leitor funcionar, então o sistema deve guardar o save, marcá-lo "leitor em falta" e relê-lo quando esse leitor existir.

### Conquistas e nível

13. Quando um jogo entra na biblioteca, o sistema deve sortear até 15 conquistas (6 fáceis, 5 médias, 3 difíceis e 1 épica), só com dados que consegue medir. Com poucos dados, sorteia menos.
14. O sistema deve manter o mesmo sorteio nas leituras seguintes.
15. Quando um save é lido, o sistema deve atualizar o progresso e o estado: bloqueada, em curso ou concluída.
16. Quando uma conquista é concluída, o sistema deve atribuir o XP uma única vez, conforme a dificuldade.
17. Se um save mais antigo for enviado, então o sistema deve manter as conquistas já ganhas.
18. O sistema deve atribuir medalhas por géneros, número de jogos, horas e conquistas.
19. O perfil deve mostrar nível, XP, medalhas e conquistas recentes.

## Regras aprovadas

- XP por conquista: fácil 50, média 100, difícil 250, épica 600.
- Passar do nível `n` ao seguinte custa `200 + 50 × (n − 1)` XP. Toda a gente começa no nível 1.
- As medalhas mostram prestígio e não dão XP.
- Um jogo sem leitor não recebe conquistas só pelas horas: espera pelo leitor.
- Ao desativar a conta, os dados mantêm-se durante os 30 dias de recuperação. Depois, os saves e a biblioteca são apagados e a conta fica anónima.

## Entregas da fase 1

1. Biblioteca, saves, horas por formulário e ficheiro, leitores de Dave the Diver e Minecraft, conquistas, XP e nível.
2. Steam, escolha entre horas divergentes, medalhas e Red Dead Redemption 2 (capítulo e percentagem primeiro).

## Métricas de sucesso

| Métrica | Valor actual | Alvo |
|---|---|---|
| Jogos com leitor próprio | 0 | 3 |
| Conquistas por jogo com leitor | 0 | 15, ou menos quando os dados não chegam |
| Progresso igual ao do jogo, nos saves de teste | n/d | 100% |

## Pressupostos aprovados

- O registo continua aberto e tudo é privado por omissão.
- O limite é 50 MB por save, com as últimas 10 versões guardadas.
- Cada conta tem 1 GB, um valor guardado por conta que pode ser aumentado.
- No site envia-se só o save leve. No Minecraft é o ficheiro `.json` da pasta `stats`; os mundos completos ficam na app para Windows, no disco do PC. A fase 2 define como o telemóvel lhes acede enquanto esse PC estiver ligado.
- A interface existe em português e inglês desde o início.
- A base de dados começa vazia, sem migrar contas da versão anterior.
- A tecnologia mantém-se: .NET, PostgreSQL e Vue.

## Riscos e dependências

- Nem todos os saves são legíveis. O critério 10 define as alternativas; o progresso nunca é inventado.
- Dave the Diver: confirmado em 21/12/2026 que o save é JSON ofuscado por XOR com uma chave fixa.
- Minecraft: as estatísticas de cada mundo são JSON.
- Red Dead Redemption 2: título legível (capítulo e percentagem); o resto parece cifrado em blocos de 16 bytes. Precisa de um teste de viabilidade. Se falhar, usa-se o título, a Steam e as horas.
- Atualizações dos jogos podem partir leitores: cada leitor tem testes com saves de exemplo sem dados pessoais.
- Um save pode ser editado. É aceitável enquanto tudo for privado; volta a ser avaliado com os perfis públicos.
- A Steam só devolve jogos e horas de perfis públicos.

## Perguntas em aberto

- Catálogo externo: IGDB é a proposta. Falta confirmar os termos de uso comercial e das capas antes de integrar.

## Alterações

- 21/12/2026: versão inicial aprovada.
- 21/12/2026: com a aprovação do design, ficaram definidos o XP, a curva de níveis, a quota, as línguas, a divisão em entregas e o tratamento de saves pesados. O critério 13 passou a ter um máximo de 15 conquistas.
- 21/12/2026: acrescentado o critério 20 (remover um jogo) e o requisito, para as fases seguintes, de descarregar no telemóvel os saves guardados no PC enquanto este estiver ligado.
- 21/12/2026: definido o que cada leitor mede. Dave the Diver: peixes caçados, espécies, profundidade, melhor mergulho, missões, receitas, melhorias de receitas e zonas de fotografia; o ouro fica de fora, porque o save só tem o saldo atual. Minecraft: blocos, detritos antigos, fabrico, distância a pé, criaturas, saltos, mortes e tempo de jogo. JSON de jogos desconhecidos: só mortes, criaturas e saltos, quando o nome é claro e único. O formato Unreal do critério 10 fica por fazer até haver um jogo que precise dele.
