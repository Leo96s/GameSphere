# Modelação de ameaças: app para PC

- Data: 23/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 88 a 125
- Estado: aprovada com o plano. Os riscos P são do servidor e do site (PR 1); os riscos A são da própria app (PR 2), os B do segundo plano (PR 3) e os C da biblioteca na app (PR 4).

## O que estamos a construir

Uma app que corre no PC da pessoa, junta os jogos instalados à biblioteca e envia sessões de jogo e saves. O PC é ligado à conta com um código confirmado no site.

```mermaid
flowchart LR
  app[App no PC] -->|1. pede um código| api[API]
  app -->|2. abre a página com o código| site[Site, com sessão]
  site -->|3. a pessoa confirma| api
  app -->|4. recebe uma chave, uma vez| api
  app -->|5. jogos, sessões e saves| api
  api -->|títulos| igdb[IGDB]
  api --> db[(PostgreSQL)]
```

Fronteiras de confiança: PC e servidor; browser e servidor; um utilizador e outro.

Ativos: chave de cada PC, biblioteca, horas, saves, lista de jogos instalados.

## Ameaças

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| P1 | Código | S | Alguém convence a pessoa a confirmar o PC de outro | Mitigar | A página mostra nome, sistema e código, avisa quando confirmar e nunca confirma sozinha; o código dura 10 minutos; os PCs ligados veem-se e desligam-se no perfil | Testes da página. Resta o risco de a pessoa ignorar o aviso |
| P2 | Código | S | Adivinhar um código ativo | Mitigar | 20^8 combinações, 10 minutos, exige sessão, 10 tentativas por minuto; quem adivinha só liga um PC alheio à sua própria conta | Teste do limite |
| P3 | Chave | I | A base de dados ou os registos revelam chaves | Mitigar | Só SHA-256 de valores aleatórios de 32 bytes; código no fragmento do endereço; nada registado | Teste da base de dados e dos registos |
| P4 | Chave | E | Uma chave roubada muda a conta ou apaga dados | Mitigar | Recusada por omissão fora dos endpoints marcados; sem apagar, sem descarregar saves, sem conta nem Steam; expira sem uso; desligada no site ou ao mudar a palavra-passe | Teste sobre todos os endpoints |
| P5 | Chave | S | A chave é entregue duas vezes | Mitigar | Entrega única, com o pedido consumido na mesma transação | Teste com pedidos simultâneos |
| P6 | API | I, T | Ver ou mudar dados de outra pessoa | Mitigar | Tudo filtrado pelo dono da chave; jogos e PCs alheios respondem 404 | Testes com dois utilizadores |
| P7 | Sessões | T | Tempo repetido ou inventado dá XP | Mitigar em parte | Sessão com chave única, limitada ao tempo que passou; a dúvida conta a menos. Inventar horas já é possível à mão e só muda o que a própria pessoa vê; rever com os perfis públicos | Testes de reenvio, ordem e simultâneos |
| P8 | Pedidos anónimos | D | Encher a tabela de códigos ou a API | Mitigar | Limite por endereço, 1000 pedidos vivos, limpeza dos expirados | Testes de limite |
| P9 | IGDB | D | Muitos títulos esgotam o limite do catálogo | Mitigar | 20 jogos por pedido, limite por utilizador, cache existente | Teste de limite |
| P10 | Nome do PC e títulos | T | Texto malicioso na página | Mitigar | Tamanho limitado, sem caracteres de controlo, sempre mostrado como texto | Teste |

### A própria app (PR 2)

Fronteiras de confiança novas: ficheiros das lojas e discos externos, que qualquer programa pode ter escrito; e o site cujo endereço a pessoa indica.

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| A1 | Chave no PC | I | Outro programa ou utilizador lê a chave | Mitigar em parte | DPAPI no Windows, serviço de segredos no Linux; sem este, ficheiro só do próprio utilizador. A chave é guardada numa só linha: um porta-chaves sem palavra-passe é um ficheiro de texto, e uma segunda linha fazia o sistema recusar as credenciais de todos os programas (corrigido em 26/12/2026). Um programa malicioso com a sessão da pessoa consegue sempre lê-la; a chave é limitada e desliga-se no site | Testes do ficheiro e das permissões |
| A2 | Rede | I | A chave é vista na rede ou enviada a outro site | Mitigar | `http` só para o próprio PC, sem redirecionamentos, chave presa ao endereço | Testes do endereço e dos pedidos |
| A3 | Ficheiros das lojas | T, D | Ficheiro malicioso ou enorme bloqueia a app ou lê fora do sítio | Mitigar | Limites de tamanho e profundidade, XML sem DTD, cada fonte isolada, só leitura, caminhos que têm de existir | Testes com ficheiros inválidos |
| A4 | Títulos | T | Texto malicioso na janela ou no site | Mitigar | Limpos e limitados, mostrados como texto; o servidor volta a validar | Testes |
| A5 | Navegador | E | Um endereço ou código recebido abre outra coisa | Mitigar | Só `http` e `https` do endereço guardado; código validado antes de abrir | Testes |
| A6 | Capas | I, T | Imagens de outro sítio ou grandes demais | Mitigar | Só do IGDB, por `https`, até 2 MB | Testes |
| A7 | Lista de jogos | I | Jogos que a pessoa não quer mostrar vão para o site | Aceitar | Só títulos, número da Steam e horas; o ecrã avisa antes de procurar; a biblioteca é privada; o servidor não guarda os que não são juntos | Texto do ecrã |
| A8 | Segunda instância | S | Outro utilizador do PC comanda a app | Mitigar | Canal só do próprio utilizador, que apenas mostra a janela | Teste |
| A9 | Dependências | T | Pacote comprometido | Mitigar | Versões exatas, ficheiro de bloqueio, auditoria no CI | CI |

### Segundo plano (PR 3)

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| B1 | Save | I | A app envia um ficheiro que não é o save | Mitigar | Só envia sozinha um único candidato claro numa pasta do jogo; na dúvida pergunta; saves são privados no site | Testes com vários ficheiros |
| B2 | Pastas dos jogos | I | Uma ligação simbólica leva a app a enviar um ficheiro de outro sítio | Mitigar | Ligações nunca são seguidas; o caminho é visto de novo ao copiar | Teste com ligações |
| B3 | Cópias em fila | I | Outro utilizador do PC lê os saves por enviar | Mitigar | Pasta 0700 e ficheiros 0600, apagados depois do envio | Teste das permissões |
| B4 | Fila | I | Horas e saves de uma pessoa seguem para a conta de outra | Mitigar | Fila apagada ao desligar na app e retida se foi desligado no site, até a pessoa responder | Testes com nova ligação |
| B5 | Programas abertos | I | A app revela o que a pessoa usa no PC | Mitigar | Só os jogos já encontrados são seguidos; nada mais é guardado, registado ou enviado | Testes dos registos |
| B6 | Anti-batota | D | A app é confundida com batota | Mitigar em parte | Sem ler memória, sem mexer em ficheiros, sem desenhar por cima. O fabricante do jogo decide sempre | Revisão do código |
| B7 | Aviso | T | Texto malicioso num aviso do sistema | Mitigar | Títulos limpos, texto escapado, sem ações nem ligações | Teste |

Atrás do Nginx, os limites por endereço são partilhados por todas as pessoas, como já acontece nas rotas da conta. A resolver antes de abrir o site.

### Biblioteca na app e jogos fora das lojas (PR 4)

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| C1 | Cópia local | I | Outro utilizador do PC, ou a conta ligada depois, vê a biblioteca | Mitigar | Pasta 0700 e ficheiros 0600, apagada ao desligar, ao ser recusada pelo site e ao ligar de novo; uma leitura em curso não a volta a escrever | Testes da cópia e do leitor |
| C2 | Respostas do site e cópia | T, D | Resposta ou ficheiro malformado ou enorme | Mitigar | Tamanho máximo por pedido, limites por lista, textos limpos, endereços só `https`; ficheiro estragado posto de lado | Testes com respostas inválidas |
| C3 | Pastas fora das lojas | I | Nomes de pastas privadas saem do PC | Mitigar | Nada é enviado antes de a pessoa confirmar cada jogo; sistema, lojas e outros utilizadores fora | Testes de que nada é pedido ao site |
| C4 | Procura | D | Um disco grande prende a procura | Mitigar | Profundidade e número de pastas limitados; ligações para fora ignoradas; um erro não para a procura | Testes dos limites |
| C5 | Conta | I, E | A chave do PC lê mais do que a app precisa | Mitigar | Só o nome, sem email nem imagem | Teste sobre todos os endpoints |

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? |
|---|---|---|---|---|---|
| Nome e sistema do PC, último uso | Reconhecer e desligar PCs | Contrato | Só o dono | Até desligar, 90 dias sem uso, ou o fim da conta | Não |
| Títulos, números da Steam e horas guardadas no PC dos jogos instalados | Juntá-los à biblioteca | Contrato, a pedido da pessoa | Só o dono; os que não são juntos não ficam guardados | Com o jogo | Título e número da Steam ao IGDB, sem identificar a pessoa |
| Nome da conta, biblioteca, conquistas, medalhas e nível, e fichas abertas | Mostrar na app, também sem ligação | Contrato | Só quem usa a conta desse PC | No PC até desligar ou mudar de conta | Não; o PC pede as capas ao IGDB |
| Nomes e caminhos de jogos fora das lojas | Perguntar se são jogos | Contrato | Só a pessoa; ficam no PC até confirmar | No PC | Não |
| Início e duração de cada sessão | Contar horas sem repetir | Contrato | Só o servidor | Com o jogo | Não |

DPIA necessária: não, pelas razões da [análise do envio de saves](save-upload.md).

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
- [x] Verificações executadas em 23/12/2026: suites do servidor e do site, ponta a ponta e ensaio com uma cópia da base de dados.
- [x] Verificações da app executadas em 23/12/2026: suite da app em Linux, dependências sem falhas conhecidas e ensaio da app real contra um site temporário (ligação, chave no serviço de segredos, importação, bandeja e PC desligado no site). A parte de Windows corre no GitHub.
