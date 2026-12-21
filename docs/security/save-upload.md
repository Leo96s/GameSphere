# Modelação de ameaças: biblioteca e envio de saves

- Data: 21/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md)
- Estado: aprovada

## O que estamos a construir

Cada pessoa envia saves de jogos, que o servidor guarda e lê para calcular progresso, conquistas e XP.

```mermaid
flowchart LR
  user[Browser] -->|HTTPS, cookie de sessão| nginx[Nginx]
  nginx --> api[API]
  api --> reader[Leitor de saves]
  api --> files[(Volume de saves)]
  api --> db[(PostgreSQL)]
  api -->|chave só no servidor| igdb[IGDB]
```

Fronteiras de confiança: browser e servidor; ficheiro enviado e leitor; servidor e IGDB; um utilizador e outro.

Activos: saves, histórico de jogo, XP, espaço em disco, disponibilidade da API, credenciais do IGDB.

## Ameaças

| ID | Fluxo ou componente | STRIDE | Ameaça | Probabilidade | Impacto | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|---|---|
| T1 | Pedidos à API | I, T | Ver, alterar ou apagar dados de outra pessoa trocando o identificador | Alta | Alto | Mitigar | Todas as consultas filtram pelo utilizador da sessão; dados alheios respondem 404 | Teste com dois utilizadores em cada rota |
| T2 | Envio | D | Ficheiro enorme ou muitos envios esgotam disco ou memória | Alta | Alto | Mitigar | 50 MB no Nginx e na API, quota de 1 GB por conta, 10 versões, 20 envios por minuto e por conta | Testes de 413, quota cheia e 429 |
| T3 | Leitor | D | JSON muito profundo ou lento bloqueia a API | Média | Alto | Mitigar | Só lê ficheiros até 8 MB e 64 níveis, numa passagem; sem ZIP nesta entrega | Teste com ficheiro hostil |
| T4 | Nome do ficheiro | T, E | `../` ou nome especial escreve fora da pasta | Média | Alto | Mitigar | Nome gerado pelo servidor, fora da pasta pública; o original serve só para mostrar | Teste com nomes perigosos |
| T5 | Leitor | E | O conteúdo do save executa código | Baixa | Alto | Mitigar | Nunca desserializar tipos nem executar conteúdo; só números com nome saem do leitor | Revisão e testes dos leitores |
| T6 | Descarregar | T | O browser interpreta o ficheiro como página | Média | Médio | Mitigar | `Content-Disposition: attachment`, `application/octet-stream` e `nosniff` | Teste dos cabeçalhos |
| T7 | XP | T, S | O cliente envia progresso ou recebe XP duas vezes | Média | Médio | Mitigar | Cálculo só no servidor; índice único por conquista | Teste de reenvio e de pedidos simultâneos |
| T8 | IGDB | I, D | Fuga da chave, destino alterado ou serviço parado | Média | Médio | Mitigar | Chave em variáveis de ambiente e nunca no endereço; destino fixo, sem redirecionamentos; 8 s de limite; título sem caracteres que alterem a pesquisa; identificador da capa validado; 4 pedidos por segundo no total e 60 por minuto e por conta; preenchimento manual. O pedido `game_time_to_beats` leva só números de jogos do catálogo, usa o mesmo limite de 4 por segundo e, ao adicionar um jogo, tem ainda um limite próprio de 5 s | Testes com catálogo em falha, título hostil e capa hostil |
| T9 | Ficheiro de horas | T, D | CSV ou JSON gigante ou com valores absurdos | Média | Baixo | Mitigar | 256 KB, 5000 linhas, horas entre 0 e 100 000 | Testes do leitor de horas |
| T10 | Conquistas partilhadas | T, I | Um save editado estraga as conquistas de todos, ou o título privado de alguém fica visível | Média | Médio | Mitigar | Objetivos de escalas fixas; o conjunto só cresce; jogos sem leitor próprio usam um hash do título; as metas de horas dos jogos do catálogo são identificadas pelo número do IGDB | Testes do gerador, do conjunto partilhado e da chave |

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? | Logs/analytics? | Exportar/apagar |
|---|---|---|---|---|---|---|---|
| Saves (podem ter IDs de conta ou nome do computador) | Guardar e ler progresso | Contrato | Só o dono | Até apagar, ou 30 dias após desativar a conta | Não | Não, nem o nome do ficheiro | Descarregar e apagar por versão |
| Biblioteca, horas e conquistas | Mostrar o histórico de jogo | Contrato | Só o dono | Até 30 dias após desativar a conta | Só o título pesquisado e números de jogos do catálogo (para os tempos de jogo) vão para o IGDB, sem identificar a pessoa. O browser pede as capas a images.igdb.com, que recebe o endereço IP | Só identificadores internos | Exportação de dados da conta |

O conjunto de conquistas de cada jogo não tem dados pessoais e mantém-se quando uma conta é apagada.

DPIA necessária: não, porque não há dados especiais, decisões com efeito significativo nem monitorização em grande escala. Rever com os perfis públicos e o chat.

## Riscos aceites

- Um save pode ser editado para ganhar conquistas. Aceite por Leonardo Silva em 21/12/2026, porque tudo é privado. Rever antes dos perfis públicos.

- Se o servidor parar a meio de um envio, pode ficar no volume um ficheiro sem registo. Ninguém lhe acede pela API, mas também não é apagado com a conta. Por aceitar ou resolver com uma limpeza periódica antes de abrir o site ao público.

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
