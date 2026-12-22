# Modelação de ameaças: catálogo do IGDB

- Data: 22/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 2, 18, 23 e 25
- Estado: por aprovar

## O que estamos a construir

O servidor pede ao IGDB a ficha, a capa, os tempos e os dados das medalhas dos jogos.

```mermaid
flowchart LR
  user[Browser] -->|1. pesquisa um título| api[API]
  api -->|2. pede o token| twitch[Twitch]
  api -->|3. título ou números de jogos| igdb[API do IGDB]
  api --> db[(PostgreSQL)]
  user -->|4. mostra a capa| images[Imagens do IGDB]
```

Fronteiras de confiança: browser e servidor; servidor e Twitch ou IGDB; browser e imagens do IGDB.

Activos: credenciais da Twitch, fichas guardadas no catálogo.

## O que sai e o que entra

- **Para o IGDB:** o texto da pesquisa, sem aspas, barras invertidas nem caracteres de controlo, e números de jogos (do IGDB ou da Steam). Nunca vai o nome, o email nem outro identificador da pessoa. O segredo da aplicação vai só para a Twitch, no corpo do pedido. O ID vai para a Twitch no corpo e para o IGDB num cabeçalho, com o token temporário.
- **Limpeza:** título e descrição cortados aos limites da biblioteca; géneros da ficha só os da nossa lista; identificador da capa só com letras, números e `_`. Nos dados das medalhas, só nomes curtos (letras minúsculas, números e `-`, até 64), números positivos, nota entre 0 e 100 e votos não negativos, com listas de tamanho limitado. O que falta fica vazio.
- **O que se guarda:** por número de jogo, a capa, os tempos, os nomes e tempos dos DLC e os dados das medalhas. O título, a descrição, os géneros e a data são copiados para a ficha da pessoa. Os dados das medalhas não são devolvidos pela API.

## Ameaças

| ID | Fluxo ou componente | STRIDE | Ameaça | Probabilidade | Impacto | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|---|---|
| C1 | Pesquisa | T | Um título altera o pedido ao IGDB | Média | Médio | Mitigar | Os caracteres que fecham ou escapam o texto são retirados | Teste com um título preparado |
| C2 | Resposta do IGDB | T | Texto ou valores preparados chegam à base de dados ou à página | Baixa | Médio | Mitigar | Limpeza acima; SQL com parâmetros; a página mostra o texto sem interpretar HTML | Testes com valores estranhos |
| C3 | Credenciais | I | O segredo da Twitch fica visível | Média | Alto | Mitigar | Só em variável de ambiente e no corpo do pedido; destinos fixos, sem redirecionamentos | Teste de que o endereço não leva dados |
| C4 | API do IGDB | D | O IGDB falha, demora ou devolve dados enormes | Média | Médio | Mitigar | 8 s de limite, 4 MB por resposta, 4 pedidos por segundo, 60 pesquisas por minuto e por conta; o jogo pode ser preenchido à mão | Testes de falha |

## Privacidade

Não há dados pessoais novos. O catálogo não diz quem tem cada jogo, e a ficha continua lá depois de o jogo ser removido de uma biblioteca. O texto da pesquisa é lembrado em memória durante um dia, sem o associar à pessoa.

As capas são pedidas pelo browser diretamente ao IGDB, que vê por isso o endereço IP de quem usa o site.

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
