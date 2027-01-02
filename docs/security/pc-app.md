# Modelação de ameaças: app para PC

- Data: 23/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 88 a 177
- Estado: aprovada com o plano. Os riscos P são do servidor e do site (PR 1); os riscos A são da própria app (PR 2), os B do segundo plano (PR 3), os C da biblioteca na app (PR 4), os D das horas das lojas e saves do Heroic os E das funções do site na app (PR 5) os F do Minecraft e das cópias completas (PR 6) os G dos jogos juntados à Steam por fora e os H dos pacotes, do arranque com o sistema e das atualizações.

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
| P4 | Chave | E | Uma chave roubada muda a conta, ou muda e apaga a biblioteca e descarrega os saves | Mitigar em parte | Recusada por omissão fora dos endpoints marcados; sem a conta, o email, a palavra-passe, a ligação da Steam e os outros PCs. Dentro da biblioteca do dono, pode mudar e apagar jogos e saves e descarregar saves, como o dono: não há como recuperar o que apagar. Há limites de 30 remoções e 30 descargas por minuto, que atrasam mas não impedem; a chave é guardada pelo sistema, expira sem uso e deixa de valer ao desligar o PC no site ou ao mudar a palavra-passe | Teste sobre todos os endpoints e testes dos limites |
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
| C5 | Conta | I, E | A chave do PC lê ou faz mais do que a app precisa | Mitigar em parte | Só o nome, sem email nem imagem da conta nem número da Steam. A chave lê a biblioteca, os saves, os jogos da conta Steam ligada e os nomes dos PCs ligados, e muda o que o critério 90 diz | Teste sobre todos os endpoints e das respostas |

### Horas das lojas e saves do Heroic

Fronteiras de confiança novas: os ficheiros do Heroic, que outro programa escreve, e a resposta de um serviço da Epic que não é oficial para terceiros.

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| D1 | Sessão do Heroic | I, E | A app lê a sessão de outro programa e usa-a sem a pessoa saber, ou desliga o Heroic | Mitigar | Só é lida depois de confirmar; só leitura, sem renovar nem guardar; usada apenas para ler horas | Testes de que nada é lido antes e de que os ficheiros não mudam |
| D2 | Sessão da Epic | I | A sessão aparece em registos, ficheiros, redirecionamentos, proxies ou pedidos ao GameSphere | Mitigar | Só vai no cabeçalho para um endereço fixo da Epic, por HTTPS, sem redirecionamentos nem cookies; escondida no texto do tipo; erros próprios sem o pedido | Testes dos registos, dos ficheiros e dos pedidos |
| D3 | Resposta da Epic | T, D | Resposta inválida, enorme ou com valores absurdos, ou o serviço muda ou recusa o acesso | Mitigar | Limites de tempo, tamanho e número de entradas; uma entrada inválida anula a resposta; as horas só sobem; a app funciona sem a Epic | Testes com uma Epic falsa |
| D4 | Chave do PC | T | Uma chave roubada sobe ou retira horas da Epic | Mitigar em parte | O servidor valida o dono, a loja e o limite de minutos, com limite de pedidos; só muda o que a própria pessoa vê, como as horas escritas à mão; desligar o PC trava a chave | Testes do endpoint e de todos os endpoints |
| D5 | Saves | I | Uma pasta partilhada leva a app a enviar o save de outro jogo | Mitigar | Pasta exclusiva só com um prefixo que não é o padrão e que mais nenhum jogo usa; na dúvida, só pastas com o nome do jogo e pergunta sempre | Testes com pastas partilhadas |
| D6 | Configuração do Heroic | T, I | A configuração aponta para qualquer sítio do disco | Mitigar | Prefixo em falta, raiz ou que contenha as pastas da pessoa é ignorado; ligações nunca são seguidas; limites de tamanho e de procura | Testes com configurações estragadas |

### Funções do site na app (PR 5)

Fronteiras de confiança novas: o ficheiro onde a app guarda um save descarregado e os ficheiros que a pessoa escolhe para enviar.

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| E1 | Descarga de saves | T | Um save descarregado escreve por cima do save do jogo ou de outro ficheiro, ou fica a meio | Mitigar | A pessoa escolhe o sítio; o nome sugerido é limpo; nunca por cima do save seguido nem dentro da pasta dele ou do jogo; limite de 50 MB e de tempo; escrito num ficheiro temporário ao lado e só depois movido | Testes dos caminhos e de descargas falhadas |
| E2 | Remoção | T | Um jogo é apagado sem querer, ou a app volta a juntá-lo | Mitigar | Confirmação com o que se perde; lista dos jogos removidos guardada no PC, que impede juntá-los sozinhos também quando são instalados depois; limite de remoções por pessoa | Testes da confirmação, da marca e do limite |
| E3 | Imagem | I, D | A imagem escolhida é outro tipo de ficheiro, grande demais ou leva dados escondidos, como o local de uma fotografia | Mitigar em parte | A app confirma o tipo e os 5 MB antes de enviar e o servidor volta a confirmar; só o dono a vê. Os dados dentro da imagem ficam, como no site e como diz a política | Testes dos tipos e tamanhos |

### Minecraft e cópias completas (PR 6)

Fronteiras de confiança novas: a linha de comandos de outro programa, os ficheiros dos launchers e dos mundos (que podem vir de outras pessoas), e a pasta das cópias.

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| F1 | Linha de comandos | I | A chave de sessão da conta Microsoft, na linha de comandos do Minecraft, é guardada, registada ou enviada | Mitigar | No sítio onde os programas são lidos, de um Java só ficam o próprio programa, `--gameDir` e `-Djava.library.path`, e nenhum programa mantém o valor de `--accessToken`; no Linux lê-se a linha de comandos dos programas abertos (Steam, Proton, Wine e Minecraft), que fica só na memória; no Windows só se pede a dos Java, com o acesso mínimo; `launcher_accounts`, `accounts.json` e semelhantes nunca são abertos | Testes do filtro, também com um programa real no Windows |
| F2 | Ficheiros dos launchers e mundos | T, D, I | Um `level.dat`, um ficheiro de um launcher ou uma ligação malicioso bloqueia a app ou leva-a a ler fora do sítio | Mitigar | Limites de tamanho, profundidade e número no NBT e no JSON; ligações que saem do launcher ignoradas; uma ligação dentro de um mundo faz a cópia falhar; nomes limpos | Testes com ficheiros estragados e ligações |
| F3 | Zip e pasta das cópias | T, I, D | Uma cópia incompleta substitui uma boa, outro utilizador lê os mundos, o disco enche, ou a app escreve no jogo | Mitigar | Nome temporário, verificação por SHA-256 de cada ficheiro e do estado do mundo antes de contar; plano dos limites antes de apagar, nunca a única; reserva de 500 MB; pasta própria 0700 e ficheiros 0600 no Linux; pasta recusada dentro de um mundo, de um jogo ou da pasta temporária; nada é escrito no jogo. Numa pasta escolhida pela pessoa, quem a lê é quem o sistema deixar | Testes das cópias, dos limites e das recusas |
| F4 | Jogadores de outros | I | Nomes e identificadores de outras pessoas que jogaram no mundo saem do PC | Mitigar | Só segue o ficheiro de estatísticas do jogador da pessoa, com o nome do mundo; perguntas e respostas ficam no PC | Testes do que é enviado |
| F5 | Índice das cópias | T | Um índice estragado ou editado esconde cópias ou leva a app a apagar outro ficheiro | Mitigar | Escrita atómica; só nomes de ficheiro, sem caminhos; um índice estragado é posto de lado e as cópias são encontradas de novo na pasta por um comentário no zip | Testes com o índice estragado |

### Jogos juntados à Steam por fora

Fronteiras de confiança novas: `shortcuts.vdf`, `localconfig.vdf` e o `steam_appid.txt` junto ao programa, que qualquer programa pode ter escrito.

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| G1 | `steam_appid.txt` | T, I | Um ficheiro de um jogo dá a outra ficha as horas de outro jogo, ou uma ligação leva a app a ler fora do sítio | Mitigar | Só algarismos e até 32 bytes; até 3 pastas acima, nunca acima do jogo nem na raiz de um disco; ligações que saem não são seguidas; 480 e o número de outro jogo do PC não contam; o servidor só aceita o que o catálogo confirma para essa ficha | Testes com ficheiros estragados, ligações e números de outros jogos |
| G2 | Ficheiros da Steam | I | O tempo de outra pessoa do PC passa para a conta de quem usa a app | Mitigar | Só a conta da Steam em uso, e só para os jogos juntados que essa conta tem agora, com o mesmo número e programa; um número de dois jogos não envia nada | Testes com duas contas |
| G3 | Ficheiros da Steam | T, D | Um ficheiro estragado ou enorme para a leitura das outras lojas ou inventa horas | Mitigar | Os limites dos ficheiros das lojas; a falha é registada sem caminho, nome nem número e não para a Epic nem o Heroic; as horas só sobem e não passam o máximo | Testes com ficheiros estragados |
| G4 | Chave do PC | T | Uma chave roubada sobe horas em nome da Steam | Mitigar em parte | Como as horas do Heroic: dono, limite de minutos e de pedidos; só muda o que a própria pessoa vê | Testes do endpoint |
| G5 | Mesmo jogo | T | Um programa dentro de uma pasta leva a app a juntar jogos diferentes | Mitigar | Programas partilhados e lançadores não contam; com dois jogos juntados na mesma pasta nenhum conta; nada da biblioteca é apagado nem junto sozinho | Testes da junção |

### Pacotes, arranque e atualizações

Fronteiras de confiança novas: o repositório no GitHub, de onde vem o código que passa a correr no PC, e o que o sistema guarda para abrir programas.

| ID | Componente | STRIDE | Ameaça | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|
| H1 | Atualizações | S, T, E | Quem controlar o repositório ou a conta do dono publica código que os PCs instalam | Aceitar em parte | O dono do repositório é a raiz de confiança. Endereço fixo no programa, em https, sem token, trocado só ao compilar; só releases `desktop-v<versão>`; nada é descarregado nem instalado sem a pessoa carregar; publicar é manual, com permissão de escrita só nesse job | Testes da fonte; revisão do workflow |
| H2 | Pacote | T | O ficheiro descarregado está incompleto ou não é o publicado | Mitigar em parte | Tamanho e SHA-256 do índice, confirmados ao descarregar e de novo antes de instalar; https. No Linux os pacotes esperam numa pasta só da pessoa (0700, na sua cache), recusada se for uma ligação, de outro dono ou aberta a outros. Sobra: o temporário e o registo do Velopack continuam em pastas partilhadas (`/tmp`); o pacote instalado e o bloqueio dos pacotes ficam na pasta da pessoa. Sem assinatura: o índice e o pacote vêm do mesmo sítio, por isso os hashes não protegem contra quem controla o repositório | Teste com um pacote alterado |
| H3 | Instalação | S | O Windows avisa de "editor desconhecido" e a pessoa habitua-se a aceitar | Aceitar | Sem certificado; o README diz de onde descarregar e o que o aviso significa | Documentação |
| H4 | Reinício | D | Reiniciar perde uma sessão, um save, um envio, uma cópia ou uma escolha | Mitigar | Só com nenhum jogo aberto (processos lidos de novo) e nada a meio; fecha como o "Sair"; confirma antes que pode substituir o ficheiro | Testes de cada motivo de espera, de uma instalação que não arranca e de um jogo aberto entre as verificações |
| H5 | Arranque | E | A entrada de arranque abre outro programa, ou volta sozinha depois de desligada | Mitigar | Só na app instalada, desligada de origem, caminho citado, `TryExec` no Linux; o que o sistema desligou não é ligado; corre com os direitos da pessoa | Testes das entradas |
| H6 | Desinstalação | D | Desinstalar apaga os dados da app | Mitigar | O pacote chama-se `GameSphereApp`, pasta diferente de `GameSphere`; a desinstalação apaga só a do pacote e retira o arranque | Teste dos nomes e prova no CI |

### I. Conquistas pelo registo do jogo (30/12/2026)

A app lê um ficheiro que o próprio jogo guarda e envia o número da Steam, os nomes internos e as datas.

| Ameaça | Mitigação | Verificação |
|---|---|---|
| Conquistas inventadas: a prova é declarada pela app, e quem a imita ou edita o ficheiro dá-se conquistas | Risco aceite, igual ao do save editado: só afeta o próprio perfil. Tem de ser revisto antes dos perfis públicos | Só fichas da própria pessoa; só nomes da lista oficial; número confirmado pelo catálogo |
| Ficheiro feito para atacar a app (grande, ligação, FIFO) | Limite de 1 MB, só sítios fixos com o número exato, ligações para fora do prefixo recusadas, leitura estrita | Testes de `Records` |
| Caminhos ou conteúdo pessoais a sair do PC | Só saem número, nomes e datas; os registos da app só têm o tipo do erro; fica guardado só um hash do que foi enviado | Revisão do código |
| Pedidos em massa ou enormes | 120 por minuto, corpo até 128 KB, 500 conquistas por pedido | Testes do servidor; o limite do corpo não é aplicado no servidor de teste |

### J. Rocket League com o jogo aberto (31/12/2026)

A app muda uma linha em ficheiros do jogo, volta a pô-la sozinha depois de uma atualização do jogo, liga-se a `127.0.0.1` na porta desses ficheiros e só lê.

| Ameaça | Mitigação | Verificação |
|---|---|---|
| Outro programa na porta finge ser o jogo e dá conquistas | Risco aceite, igual ao do save editado: só afeta o próprio perfil. Tem de ser revisto antes dos perfis públicos | Máximos por campo e datas limitadas no servidor |
| Mensagens feitas para atacar a app (enormes, cortadas, lixo) | 1 MB por mensagem, a leitura recomeça no início da mensagem seguinte, bytes que não são UTF-8 substituídos, erros descartados sem registar o conteúdo, ligação só de leitura | Testes de `RocketLeague` |
| Ficheiro do jogo estragado, ou deixado mudado | Só uma linha, cópia antes, escrita atómica, sem ligações nem ficheiros só de leitura, intenção guardada antes de escrever (sem isso, nada muda), reposto ao desligar e ao desligar o PC; o que não puder ser reposto é avisado e fica guardado para outra tentativa | Testes com ficheiros em pastas temporárias. Desinstalar a app não repõe: o ecrã avisa |
| Escrever sem a pessoa pedir: por cima de uma atualização a meio, com o jogo aberto, sem parar, ou ao mesmo tempo que ligar ou desligar | Só sem pausa e com o jogo fechado, visto outra vez depois de guardar e antes de escrever; só quando data e tamanho são iguais em duas voltas; um só escritor de cada vez; cópia antes e mudança guardada antes; se a escrita falhar, ou a linha voltar a desaparecer pouco depois, esperas crescentes até 5 minutos | `RocketLeagueRepairTests` |
| Dados dos outros jogadores guardados ou enviados | Deitados fora na leitura; nomes só em memória para "Quem és tu?"; o número da partida vai num hash com a conta | Teste do `MatchTracker` |
| Partidas ou totais na ficha de outra pessoa, ou em massa | Só fichas próprias e do jogo do catálogo; 60 pedidos por minuto; corpo até 4 KB; chave única por ficha | Testes do servidor; o limite do corpo não é aplicado no servidor de teste |

### K. App leve e servidor a acordar (02/01/2027)

| Ameaça | Mitigação | Verificação |
|---|---|---|
| O pedido que acorda o servidor é usado para o cansar | Responde 204 sem ler base, sessão, chave nem corpo, e tem limite próprio | `WarmUpTests` |
| O pedido leva a chave do PC para um servidor que ainda não respondeu | Vai sem chave e sem cookies | `ServerWakeTests` |
| As tentativas da app impedem o servidor de recuperar | Um só pedido de cada vez, com tempos fixos, e depois o ritmo normal | `ServerWakeTests` |
| Um envio repete-se porque o servidor acordou a meio | Sessões e partidas têm chave própria; um save que falhou a meio é procurado no site antes de seguir outra vez | `WakingIndependentTests` |
| Um ficheiro antigo passa a ser lido de outra forma e perde dados | Mesmo formato, com exemplos da versão anterior; um ficheiro estragado é posto de lado | `FileFormatTests` |
| A versão do .NET dentro do pacote tem uma falha conhecida | Versão fixa no projeto e auditoria de pacotes no GitHub | `ci.yml` |

Limite conhecido: atrás de um intermediário, o limite por endereço é partilhado por todos. Para este pedido não faz mal, porque um pedido recusado também acorda o servidor. Fica resolvido com a publicação do servidor.

### L. Mudanças feitas sem ligação (02/01/2027)

| Ameaça | Mitigação | Verificação |
|---|---|---|
| Uma mudança antiga apaga outra mais recente feita noutro sítio | O site compara as horas e escreve num só passo; a mais antiga é recusada com `change_outdated` | Testes do servidor com pedidos ao mesmo tempo |
| Uma hora inventada para ganhar sempre | No futuro conta como agora; só mexe nos jogos da própria conta, onde quem a manda já pode mudar tudo | Testes do servidor |
| O que esperava por uma conta segue para outra | Ligar outra vez retém a fila até a pessoa decidir; o número do jogo é de uma só conta e o site recusa os dos outros | Testes da app e do servidor |
| O texto de uma review fica no PC de quem partilha o computador | Na pasta da app, que só a própria pessoa lê; desligar o PC apaga-o | Testes da app |
| Um ficheiro estragado faz perder a fila | Escrita completa ou nenhuma; uma mudança estragada não leva as sessões nem os saves | Testes da app |
| Repetições sem fim cansam o servidor | Uma mudança por jogo e por campo, e o ritmo que já existe | Testes da app |

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? |
|---|---|---|---|---|---|
| Nome e sistema do PC, último uso | Reconhecer e desligar PCs | Contrato | Só o dono | Até desligar, 90 dias sem uso, ou o fim da conta | Não |
| Títulos, números da Steam e horas guardadas no PC dos jogos instalados | Juntá-los à biblioteca | Contrato, a pedido da pessoa | Só o dono; os que não são juntos não ficam guardados | Com o jogo | Título e número da Steam ao IGDB, sem identificar a pessoa |
| Nome da conta, biblioteca, conquistas, medalhas e nível, e fichas abertas | Mostrar na app, também sem ligação | Contrato | Só quem usa a conta desse PC | No PC até desligar ou mudar de conta | Não; o PC pede as capas ao IGDB |
| Nomes e caminhos de jogos fora das lojas | Perguntar se são jogos | Contrato | Só a pessoa; ficam no PC até confirmar | No PC | Não |
| Saves descarregados, estado da Steam, jogos da conta Steam e lista de PCs | Fazer na app o que se faz no site | Contrato, a pedido da pessoa | Só quem usa a conta desse PC | O save fica onde a pessoa o guardar; o resto enquanto a app o mostra | Não |
| Mensagem de contacto escrita na app, com o save se autorizado | Corrigir o problema ou avaliar a ideia | Os mesmos do contacto no site | O projeto, por email | Como no site | Serviço de email |
| Início e duração de cada sessão | Contar horas sem repetir | Contrato | Só o servidor | Com o jogo | Não |
| Linha de comandos dos programas abertos no Linux, só dos Java no Windows, e pasta de trabalho dos Java no Linux | Saber que jogo está aberto (Steam, Proton, Wine, Minecraft) | Contrato | Só a app, no PC | Na memória, enquanto o programa está aberto; a chave de sessão do Minecraft é descartada na leitura; nada é guardado nem enviado | Não |
| Estatísticas de cada mundo do Minecraft, com o nome do mundo | Conquistas e progresso | Contrato | Só o dono | Como os outros saves | Não |
| Cópias completas dos mundos e de saves grandes, o índice delas e os nomes e identificadores dos jogadores | Recuperar um mundo ou um save e saber qual é o jogador da pessoa | Contrato, a pedido da pessoa | Só o utilizador do PC | No PC, até a pessoa apagar ou dar o lugar a uma nova | Não |
| Horas da conta da Epic e do Heroic nos jogos da biblioteca | Mostrar as horas jogadas fora da app | Contrato, a pedido da pessoa | Só o dono | Até desligar a Epic em todos os PCs que a tenham ligada (as da Epic), ou com o jogo | A app pede as horas à Epic Games a partir do PC |
| Tempo que a Steam contou nos jogos juntados por fora | Mostrar as horas jogadas fora da app | Contrato, a pedido da pessoa | Só o dono | Com o jogo | Não |
| Número da Steam do jogo oficial que o programa diz ser | Confirmar que o tempo é desse jogo | Contrato, a pedido da pessoa | Só o servidor, no pedido | Não é guardado | Ao IGDB, sem identificar a pessoa |
| Número dado pela Steam ao jogo juntado e caminho do programa | Reconhecer o jogo e ler o tempo e os saves | Contrato | Só a app, no PC | No PC, com o jogo | Não |
| Endereço IP do PC | Procurar e descarregar versões novas da app | Interesse legítimo (manter a app atualizada) | GitHub | O que o GitHub aplicar; a app não o guarda | Sim, para o GitHub, sem dados da conta nem do PC |
| Números de cada partida de Rocket League, data, modo, feitos e totais escritos | Conquistas e totais | Consentimento, ao ligar o jogo; contrato nos totais escritos | Só o dono | Com o jogo | Não |
| Identificador da pessoa no Rocket League | Saber qual é o jogador da pessoa | Consentimento | Só a app, no PC | No PC, até "Não sou eu" ou apagar os dados da app | Não |
| Sessão da Epic guardada pelo Heroic | Ler as horas | Consentimento, ao ligar a Epic | Só a app, no PC, enquanto lê | Não é guardada pela app | Só para a Epic Games, que a emitiu; nunca para o GameSphere |

DPIA necessária: não, pelas razões da [análise do envio de saves](save-upload.md).

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
- [x] Verificações executadas em 23/12/2026: suites do servidor e do site, ponta a ponta e ensaio com uma cópia da base de dados.
- [x] Verificações da app executadas em 23/12/2026: suite da app em Linux, dependências sem falhas conhecidas e ensaio da app real contra um site temporário (ligação, chave no serviço de segredos, importação, bandeja e PC desligado no site). A parte de Windows corre no GitHub.
- [x] Horas das lojas, servidor e site: suites executadas em 26/12/2026.
- [ ] Horas das lojas e saves do Heroic: suite da app em Linux e Windows e ensaio com uma cópia dos dados e uma leitura real.
