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
| T3 | Leitor | D | Ficheiro muito profundo, muito grande depois de descomprimir ou lento bloqueia a API | Média | Alto | Mitigar | Só lê ficheiros até 8 MB; sem ZIP. A leitura automática tira no máximo três camadas (gzip, zlib, Base64, UTF-16 e XOR, este só como última), com 32 MB somando o que sai de todas (contados enquanto lê; o XOR conta quando é aceite), 64 níveis, 200 000 valores e 2 segundos. Os candidatos de XOR são validados numa amostra e partilham a mesma memória. No máximo duas leituras automáticas ao mesmo tempo. O JSON tolerante só corre quando o normal recusa, é reescrito sem recursão como JSON estrito e tem os mesmos limites, com o que a reescrita acrescenta contado nos 32 MB; o trabalho sobre um nome faz-se uma vez, por muito longo que seja e por muitos valores que o herdem; os textos das listas contam como valores. O GVAS do Unreal só é reconhecido pela assinatura e é reescrito como JSON estrito: cada tamanho, comprimento e quantidade é verificado contra o que resta do bloco antes de ser usado, uma quantidade nunca reserva memória, os textos que não são usados só são validados, sem cópia, um texto UTF-16 só é convertido se o resultado ainda couber nos 32 MB, a profundidade é a mesma, o JSON produzido conta nos 32 MB e o prazo é verificado também ao saltar propriedades. XML com DTD proibido e sem resolver externo, com o prazo verificado a cada bloco e no máximo 10 000 atributos por elemento | Testes com ficheiros hostis (incluindo GVAS cortado, alterado, com quantidades absurdas e muito fundo), bomba de descompressão, camadas a mais, atributos a mais, memória, leituras simultâneas e tempo |
| T4 | Nome do ficheiro | T, E | `../` ou nome especial escreve fora da pasta | Média | Alto | Mitigar | Nome gerado pelo servidor, fora da pasta pública; o original serve só para mostrar | Teste com nomes perigosos |
| T5 | Leitor | E | O conteúdo do save executa código | Baixa | Alto | Mitigar | Nunca desserializar tipos nem executar conteúdo; só números com nome saem do leitor | Revisão e testes dos leitores |
| T6 | Descarregar | T | O browser interpreta o ficheiro como página | Média | Médio | Mitigar | `Content-Disposition: attachment`, `application/octet-stream` e `nosniff` | Teste dos cabeçalhos |
| T7 | XP | T, S | O cliente envia progresso ou recebe XP duas vezes | Média | Médio | Mitigar | Cálculo só no servidor; índice único por conquista | Teste de reenvio e de pedidos simultâneos |
| T8 | IGDB | I, D | Fuga da chave, destino alterado ou serviço parado | Média | Médio | Mitigar | Chave em variáveis de ambiente e nunca no endereço; destino fixo, sem redirecionamentos; 8 s de limite; título sem caracteres que alterem a pesquisa; identificador da capa validado; 4 pedidos por segundo no total e 60 por minuto e por conta; preenchimento manual. O pedido `game_time_to_beats` leva só números de jogos do catálogo, usa o mesmo limite de 4 por segundo e, ao adicionar um jogo, tem ainda um limite próprio de 5 s | Testes com catálogo em falha, título hostil e capa hostil |
| T9 | Ficheiro de horas | T, D | CSV ou JSON gigante ou com valores absurdos | Média | Baixo | Mitigar | 256 KB, 5000 linhas, horas entre 0 e 100 000 | Testes do leitor de horas |
| T10 | Conquistas partilhadas | T, I | Um save editado estraga as conquistas de todos, ou o título privado ou um nome do save fica visível | Média | Médio | Mitigar | Objetivos de escalas fixas; o conjunto só cresce; jogos sem leitor próprio usam um hash do título, só guardam chaves de um dicionário fechado e têm no máximo 40 medidas de save; de uma coleção só sai quantas entradas tem, nunca os textos; as metas de horas dos jogos do catálogo são identificadas pelo número do IGDB | Testes do gerador, do dicionário, do máximo, do conjunto partilhado e da chave |

## Review e imagem de um jogo (22/12/2026)

Cada pessoa pode escrever uma review e juntar uma imagem (JPG, PNG ou WebP até 5 MB) a um jogo seu. A imagem fica no mesmo volume dos saves, com um nome gerado pelo servidor.

| ID | Fluxo ou componente | STRIDE | Ameaça | Probabilidade | Impacto | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|---|---|
| T11 | Review e imagem | I, T | Ler ou mudar a review ou a imagem de outra pessoa | Alta | Alto | Mitigar | Todas as consultas filtram pelo utilizador da sessão; dados alheios respondem 404. A imagem exige sessão e a chave atual | Teste com dois utilizadores em cada rota |
| T12 | Imagem | E, T | SVG ou página com nome de imagem executa código no browser | Média | Alto | Mitigar | Lista de tipos aceites pelos primeiros bytes; nome e `Content-Type` do cliente ignorados; servida com o tipo detetado e `nosniff`; a CSP não muda | Testes com SVG, HTML com nome `.png` e ficheiros truncados |
| T13 | Envio de imagem | D | Ficheiros grandes ou muitos envios esgotam o disco | Alta | Médio | Mitigar | 6 MB no Nginx e 5 MB na API, 20 envios por minuto e por conta, quota partilhada com os saves, verificada com o utilizador bloqueado; 600 leituras por minuto e por conta | Testes de 413, quota, envios simultâneos e 429 |
| T14 | Texto da review | T, E | Texto com HTML executa no browser | Média | Médio | Mitigar | Mostrado sempre como texto | Teste com HTML no texto |
| T15 | Ficheiros | I | Ficam imagens depois de trocar, remover o jogo ou apagar a conta | Média | Médio | Mitigar | Apagadas nos três casos | Testes dos três casos |

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? | Logs/analytics? | Exportar/apagar |
|---|---|---|---|---|---|---|---|
| Saves (podem ter IDs de conta ou nome do computador) | Guardar e ler progresso | Contrato | Só o dono | Até apagar, ou 30 dias após desativar a conta | Não | Não, nem o nome do ficheiro | Descarregar e apagar por versão |
| Review e imagem (a imagem pode trazer o local de uma fotografia) | Ficha pessoal do jogo | Contrato | Só o dono | Até apagar ou trocar, remover o jogo, ou 30 dias após desativar a conta | Não | Não | Mudar e apagar a review; trocar a imagem |
| Biblioteca, horas e conquistas | Mostrar o histórico de jogo | Contrato | Só o dono | Até 30 dias após desativar a conta | Só o título pesquisado e números de jogos do catálogo (para os tempos de jogo) vão para o IGDB, sem identificar a pessoa. O browser pede as capas a images.igdb.com, que recebe o endereço IP | Só identificadores internos | Exportação de dados da conta |

O conjunto de conquistas de cada jogo não tem dados pessoais e mantém-se quando uma conta é apagada.

DPIA necessária: não, porque não há dados especiais, decisões com efeito significativo nem monitorização em grande escala. Rever com os perfis públicos e o chat.

## Capítulos, motivo da não leitura e página do dono (30/12/2026)

- De um capítulo guarda-se só uma impressão (SHA-256 com o jogo), por ficha e nome de ficheiro. Um nome curto pode ser adivinhado por quem tenha a base de dados.
- O envio leva a data do ficheiro, que é editável como o próprio save. Uma ordem aprendida com saves editados só afeta o próprio enquanto duas pessoas não a mostrarem; duas contas combinadas afetam os outros.
- Um jogo novo no mesmo ficheiro reconhece-se quando um contador ou marca baixa. Sem valores para comparar, ou se o jogo novo já passou os anteriores, um capítulo ainda não visto com data mais recente conta como avanço. Para guardar essa comparação, ficam com cada capítulo os valores lidos (só chaves do dicionário e números).
- Uma ordem confirmada primeiro impede que a contrária seja aprendida depois, mesmo que a primeira esteja errada.
- Os jogos sem catálogo são distinguidos na página do dono por um HMAC da chave do jogo com o segredo do servidor, nunca pelo título.
- Para cada save sem leitura guarda-se o motivo (formato desconhecido, cifrado ou comprimido, sem nada contável, limite). A página do dono exige conta Admin ativa no servidor e só mostra dados agregados e nomes do catálogo.

## Riscos aceites

- Um save pode ser editado para ganhar conquistas. Aceite por Leonardo Silva em 21/12/2026, porque tudo é privado. Rever antes dos perfis públicos.

- A leitura automática recusa os contadores que estão sob um nome de outras pessoas (amigos, equipa, classificações e semelhantes), mas uma lista com outro nome ainda pode dar como próprios os números de outra pessoa. Só saem números com chaves do dicionário, nunca o nome. Limitação conhecida.

- Na leitura automática, uma melhor marca dentro de uma lista de várias pessoas pode ser de outra. Nomes diferentes com valores diferentes para a mesma medida (incluindo duas listas da mesma coisa) ficam ambíguos e não dão medida. Limitações aceites nas precisões de 23/12/2026.

- Um save inventado de um jogo sem leitor próprio pode criar o conjunto partilhado com medidas que o jogo não tem, até ao máximo de 40. Aceite pelo dono em 22/12/2026, na aprovação do plano, enquanto o site for privado. Rever antes de o abrir ao público.

- Se o servidor parar a meio de um envio, pode ficar no volume um ficheiro sem registo. Ninguém lhe acede pela API, mas também não é apagado com a conta. Por aceitar ou resolver com uma limpeza periódica antes de abrir o site ao público.

- O servidor não converte as imagens, por isso os dados escondidos nelas, como a localização de uma fotografia, ficam guardados e são devolvidos, só ao dono. Aceite enquanto tudo for privado; tem de ser tratado antes dos perfis públicos.

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
