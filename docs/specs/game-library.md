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
2. Quando o jogo é confirmado, o sistema deve criar a ficha com capa, descrição, géneros, data de lançamento e, quando o IGDB os tem, os tempos de jogo (critério 25).
3. Se o catálogo externo falhar, então o sistema deve guardar o save e permitir preencher a ficha à mão.
4. Quando chega um save novo do mesmo jogo, o sistema deve manter as versões anteriores.
5. O sistema deve permitir ao dono descarregar e apagar os seus saves.
6. Se outro utilizador pedir um save alheio, então o sistema deve recusar.
7. Se o ficheiro exceder o limite ou for inválido, então o sistema deve rejeitá-lo com o motivo.
23. Onde mostrar dados ou capas do catálogo, o sistema deve indicar o IGDB como origem, num sítio fixo e visível, com ligação.
20. Quando o dono remove um jogo e confirma, o sistema deve apagar esse jogo com os seus saves e horas.
25. Quando o IGDB tem os tempos de um jogo, o sistema deve mostrar nos detalhes a história, o ritmo normal, completar tudo e o tempo de cada DLC. Se não houver dados, então a secção não deve aparecer.
26. Se o IGDB falhar ou demorar mais de 5 segundos ao dar os tempos quando o jogo é adicionado, então o sistema deve adicionar o jogo na mesma, ler os tempos mais tarde e acrescentar as conquistas de horas nessa altura.

### Horas

8. O sistema deve aceitar horas por formulário, ficheiro JSON/CSV, conta Steam, sessões da app para PC e totais da Epic e do Heroic lidos por ela (critérios 126 a 138) e tempo que a Steam contou nos jogos juntados a ela por fora (critérios 159 a 167).
9. Se duas fontes divergirem, então o sistema deve mostrar ambas e usar a que o utilizador escolher, sem as somar.

### Leitura do save

10. O sistema deve tentar, por ordem: leitor do jogo, leitura automática (critério 61), conquistas da Steam e horas jogadas.
11. O sistema deve mostrar de que fonte veio cada progresso.
30. O sistema deve dar a cada jogo ligado à Steam as conquistas oficiais desse jogo. As já ganhas entram na primeira leitura, com a data da Steam. Se a Steam não der a data, fica a da leitura.
31. O sistema deve fixar a dificuldade de cada conquista da Steam na primeira leitura, pela percentagem de jogadores que a têm: 50% ou mais é fácil, de 20% a 50% média, de 5% a 20% difícil, de 2% a 5% épica, de 0,5% a 2% lendária e menos de 0,5% única. Se não houver percentagem, então a conquista espera pela leitura seguinte. O conjunto é partilhado por todos, é lido de novo ao fim de 7 dias e só ganha conquistas, nunca as perde.
32. Se a Steam falhar num jogo ou o perfil for privado, então o sistema deve manter o que havia, ler os outros jogos e tentar de novo passada uma hora.
33. Se uma conquista da Steam escondida estiver por ganhar, então o sistema não deve devolver o nome, a descrição nem a imagem.
35. Quando um jogo tem conquistas da Steam, a ficha deve mostrá-las na mesma lista das outras, com imagem, nome, descrição, dificuldade, XP, raridade e data (critérios 206 a 212).
36. As conquistas da Steam escondidas e por ganhar devem aparecer numa só linha, com quantas faltam e a indicação de que se revelam ao serem ganhas. Uma já ganha noutra cópia do jogo é mostrada.
37. Quando a pessoa vai trocar o jogo da Steam de uma ficha que já tem um, o site deve avisar o que é apagado e pedir confirmação.
38. Enquanto houver conquistas por ler, o perfil deve dizer de quantos jogos e atualizar o número sozinho.
39. Se a pessoa pedir uma atualização, o sistema não deve voltar a pedir as conquistas de um jogo lido ou tentado há menos de 10 minutos, salvo se as horas dele mudaram. Um jogo cuja leitura semanal chegue dentro de 50 a 60 minutos também conta como recente, e é lido dentro dessa hora.
40. Se a conta Steam for desligada ou trocada enquanto a Steam responde, então o sistema não deve gravar nada da conta anterior ao escolher um jogo, atualizar ou importar.
12. Se nenhum leitor funcionar, então o sistema deve guardar o save, marcá-lo "leitor em falta" e relê-lo quando esse leitor existir.
54. Quando recebe um save de PC do Red Dead Redemption 2, o sistema deve reconhecê-lo pelo conteúdo, com qualquer nome de ficheiro, e ler a última percentagem do título, arredondada para baixo.
55. Se o save do Red Dead Redemption 2 estiver cortado ou o título não tiver uma percentagem entre 0 e 100, então o sistema deve guardá-lo sem progresso, marcado "leitor em falta".
57. Quando o servidor tem a chave e o save do Red Dead Redemption 2 bate certo (assinatura, soma de verificação, cada tabela de estatísticas uma única vez e percentagem da tabela igual à do título), o sistema deve ler 28 estatísticas: abates, tiros na cabeça, tiros certeiros, inimigos desarmados, chapéus arrancados a tiro, execuções, golpes corpo a corpo, contra-ataques, armas arremessadas, abate mais longínquo, usos do Dead Eye, pessoas laçadas e amarradas, animais esfolados e rastreados, peixes e quilos de peixe, plantas colhidas, objetos fabricados, provisões e medicamentos usados, quilómetros a cavalo e a pé, corpos revistados, emboscadas, encontros únicos, quedas sobrevividas e cabanas descobertas.
58. Se não houver chave, ou algo não bater certo, então o sistema deve contar só a percentagem, sem erro. Uma estatística em falta, repetida, negativa, infinita ou absurda é ignorada. Uma medida somada com algum detalhe inválido fica sem valor.
59. Quando o sistema arranca com a chave, deve reler uma vez os saves do Red Dead Redemption 2 guardados sem ela, ou com uma chave errada depois corrigida, e dar as conquistas que faltavam. Uma releitura sem a chave certa não apaga o que já foi lido. Uma chave mal escrita não impede o arranque e é avisada, sem a mostrar.
60. A chave não deve aparecer no repositório, nos registos nem nas respostas. Do save só se guardam os números destas medidas.
61. Quando nenhum leitor próprio reconhece o save, o sistema deve tentar a leitura automática: tira até três camadas (gzip, zlib, Base64 do ficheiro todo, UTF-16 e XOR de chave repetida de 1 a 16 bytes) e interpreta JSON, XML ou INI (`nome=valor` ou `nome: valor`). O XOR só conta quando é a última camada tirada e o que está por baixo dá pelo menos uma medida: XOR por fora de Base64, UTF-16, gzip ou zlib fica de fora e o save fica marcado "leitor em falta".
62. A leitura automática só deve contar um nome quando todas as palavras dele são conhecidas de um dicionário fechado. Limites, objetivos, recordes, contadores de uma sessão ou de uma pessoa, saldos de moedas e de recursos, tempo de jogo e nomes desconhecidos ficam de fora. A distância precisa da unidade no nome e sai em quilómetros. A percentagem só conta acima de 1 e até 100. Ficam também de fora:
    - qualquer contador com um destes nomes num nível acima (incluindo o elemento XML e a secção do INI): máximos e mínimos, objetivos, períodos (sessão, dia, semana, mês, atual, último, melhor, recorde, média), definições (opções, controlos, teclas) e preços ou recompensas;
    - qualquer contador com um nome de outras pessoas num nível acima (amigos, grupo, equipa, aliados, guilda, clã, esquadrão, classificações, recordes de pontuação, rivais e adversários). Como contador, `friends` continua a contar amigos. Uma lista com outro nome ainda pode contar os números de outra pessoa; é uma limitação conhecida;
    - um verbo ou objeto no singular sozinho (`jump`, `dodge`, `trade`), sem palavra de contagem nem qualificador;
    - `times` ou `player` com `killed`, `defeated` ou `slain`, e `defeats` com um qualificador de inimigo, porque não se sabe quem morreu. `playersKilled` conta como abates de jogadores.

    Os nomes que a leitura antiga de JSON aceitava continuam a contar, mesmo colados ou em maiúsculas (`totalkills`, `KILLCOUNT`). Os abates de inimigos (`enemiesKilled`) são os abates (`mobs`); se o save tiver também o total sem qualificador, vale o total.
63. Se a mesma medida aparecer com valores diferentes no mesmo save, então o sistema deve deixá-la de fora; com valores iguais conta uma vez. Só contam valores de 0 a 1 000 000 000 000, arredondados para baixo. Num par nome e valor com mais de um número vale `value`, depois `count`, depois `amount`, em JSON e em XML.
64. Se o save estiver cortado, cifrado, tiver DTD ou passar um limite (8 MB à entrada, 32 MB somando o que sai de todas as camadas, 64 níveis, 200 000 valores, 10 000 atributos num elemento XML ou 2 segundos), então o sistema deve guardá-lo sem erro, marcado "leitor em falta". No máximo correm duas leituras automáticas ao mesmo tempo, e os 2 segundos contam depois da espera.
65. Nenhum nome escrito no save deve sair do leitor: a base de dados, os registos e as respostas só levam as chaves do dicionário. Os nomes das coisas marcadas (188) não saem do leitor, e dos capítulos só sai a impressão (189).
66. O sistema deve mostrar cada medida da leitura automática como "Conceito (qualificador)" em português e em inglês. As escalas das conquistas vêm da frequência do conceito (rara, normal, frequente ou muito frequente), nunca do save.
67. Um jogo sem leitor próprio não deve passar de 40 medidas de save, mesmo com envios simultâneos. As que já existem no conjunto têm prioridade e as novas entram pela ordem do dicionário; cada save guarda só essas medidas, no envio e na releitura. As horas, a Steam e os capítulos passados não contam.
68. Quando o sistema arranca, deve reler uma vez os saves guardados sem leitor, sem mudar as horas, a Steam nem as conquistas já ganhas. Se a leitura nova não der nada e o save já tiver medidas, então ficam o leitor e as medidas anteriores.

### Conquistas e nível

13. Quando chega o primeiro save legível de um jogo que ninguém tinha, o sistema deve sortear várias conquistas de save por cada dado que consegue medir, de fáceis a épicas e, nos dados sem um máximo conhecido (como blocos partidos, distância ou criaturas), também lendárias e únicas. Quanto mais informação o jogo tiver, mais conquistas recebe. Só os jogos sem leitor próprio têm um máximo (critério 67). Os dados com metas fixas não são sorteados (critério 56).
14. O sistema deve guardar esse conjunto e usá-lo para todas as pessoas que adicionarem o jogo, sem o voltar a sortear. As conquistas de horas e as da percentagem do Red Dead Redemption 2 não são sorteadas: seguem os critérios 27 e 56.
21. Quando um save traz um dado nunca visto nesse jogo, o sistema deve acrescentar as conquistas de save desse dado, sem mudar as existentes. Quando uma escala ganha metas no fim, os conjuntos já criados recebem-nas, e quem as tinha passado num save guardado fica com elas, com a data do primeiro save que lá chegou.
22. Se o save for de um jogo diferente do da ficha, então o sistema deve recusá-lo com o motivo.
56. O sistema deve dar pela percentagem do Red Dead Redemption 2 as metas 10, 20, 30, 40, 50, 60, 70, 80, 90 e 100, iguais para todas as pessoas: até 30 fáceis, até 60 médias, até 90 difíceis e 100 épica.
15. Quando um save é lido, o sistema deve atualizar o progresso e o estado: bloqueada, em curso ou concluída.
16. Quando uma conquista é concluída, o sistema deve atribuir o XP uma única vez, conforme a dificuldade. As conquistas de save ficam sempre ganhas; as de horas seguem o critério 28 e as da Steam o critério 34.
17. Se um save mais antigo for enviado, então o sistema deve manter as conquistas de save já ganhas. As conquistas de horas seguem as horas que contam (critério 28).
18. O sistema deve atribuir medalhas, com oito níveis (critério 50), pela biblioteca, horas, dedicação, épocas, conquistas, saves e géneros e, com os dados do IGDB, pelos estilos, ambientes, companhia, perspetiva, séries, estúdios e aclamados.
19. O perfil deve mostrar nível, XP, medalhas e conquistas recentes.
27. O sistema deve dar a todos os jogos conquistas de horas. A última meta é a primeira da escala que chega ao dobro do tempo total (jogo mais DLC), com um mínimo de 10 horas; nos jogos sem fim é 5000 horas e sem dados é 200 horas. Os jogos do catálogo têm as suas metas, identificadas pelo número do IGDB. Se os tempos mudarem, só se acrescentam metas; as que já existem ficam. Uma verificação ao arrancar e de hora a hora acrescenta as metas e as conquistas que ficaram por fazer, por exemplo depois de uma falha.
28. Quando as horas que contam descem, quando a pessoa muda de fonte das horas ou desliga a Steam, o sistema deve retirar as conquistas de horas que deixam de estar certas, com o respetivo XP. Se voltarem a estar certas, então o sistema deve atribuí-las de novo.
34. Quando a pessoa desliga a Steam, liga-a de novo ou muda o jogo da Steam de uma ficha, o sistema deve apagar as conquistas de origem Steam (as detetadas pela app ficam, salvo ao mudar o jogo da Steam da ficha, que retira as do jogo anterior das duas origens), com o respetivo XP. Além da remoção do jogo da biblioteca (critério 20), em mais nenhum caso as retira.
29. O sistema deve dar conquistas gerais, com XP, pelo número de jogos com 1 hora ou mais e pelo total de horas da biblioteca. Um jogo repetido (o mesmo título, o mesmo jogo do catálogo ou o mesmo jogo da Steam, também em cadeia) conta uma vez, com as horas mais altas.
41. O sistema deve dar também conquistas gerais pelo número de jogos a 100% (todas as conquistas da Steam ganhas, juntando as cópias com o mesmo jogo da Steam) e de jogos dedicados (100 horas ou mais, pelas horas que contam). Um jogo repetido (como no critério 29) conta uma vez e um jogo sem conquistas da Steam não conta para os 100%. Se a Steam acrescentar conquistas, então o jogo pode deixar de estar a 100%, com o XP dessa meta, e a página deve dizê-lo.
    Limite conhecido: uma conquista que a Steam retire continua no conjunto (critério 31), por isso esse jogo pode não chegar aos 100%.
42. Onde mostrar conquistas de um jogo ou a escala de dificuldades, o sistema deve mostrar a dificuldade numa etiqueta com o nome e uma cor própria (na lista de um jogo, um quadrado liso da cor com o nome), com o XP ao lado: fácil cinzenta, média verde, difícil azul, épica roxa, lendária dourada com brilho, única vermelha e God Gamer preta com contorno de várias cores. O texto tem contraste de 4,5:1 ou mais em claro e escuro, e o brilho para com "reduzir movimento". As conquistas gerais mostram antes o nível (critério 51).
50. Cada medalha deve ter oito níveis: bronze, prata, ouro, platina, diamante, épico (roxo), lendário (dourado, com um brilho que passa) e único (vermelho). As conquistas gerais têm ainda God Gamer (preto, com contorno de várias cores).
51. A página das medalhas deve mostrar as quatro conquistas gerais em chips, no formato das medalhas, na secção "Conquistas gerais", depois de "Quase a ganhar" e antes dos filtros, com o valor, o progresso até à próxima meta, as metas e o XP ganho e total. Não entram na contagem das medalhas, nos filtros, em "Quase a ganhar" nem no perfil.
52. O nível de uma conquista geral é o mais alto com todas as metas cumpridas. Cada meta dá logo o seu XP, também a primeira de duas do mesmo nível. Um nível sem metas nesse grupo é saltado.
53. A partir de épico, o chip mantém seis pernas e troca os riscos por 1 a 4 estrelas, para o nível se perceber sem ver a cor. O número e o desenho têm contraste de 4,5:1 ou mais, também sob o brilho, que para com "reduzir movimento".

### Ficha do jogo

43. O sistema não deve mudar o nome, a data, os géneros, a descrição nem a ligação ao catálogo de um jogo que já existe. A ficha mostra-os só para leitura e diz quando faltam. Um nome errado só se corrige removendo o jogo e criando-o de novo.
44. Quando o dono escolhe o estado (no topo da ficha) ou a cor da caixa (nos detalhes), o sistema deve guardar logo, sem botão. Se falhar, então deve voltar ao anterior e avisar. Mudar um não desfaz o outro.
45. Os estados são Por jogar, A jogar, Em pausa, Terminado, 100% completo, Abandonado e Arquivado, todos no filtro da biblioteca. Um jogo novo entra como "A jogar". "100% completo" conta também como terminado nas medalhas. Mudar o estado não tira horas, conquistas nem XP.
46. O dono pode dar a cada jogo uma review, com uma nota inteira de 0 a 10, obrigatória, e um texto opcional até 4000 letras, mudá-la e apagá-la. Só ele a vê. O sistema deve recusar notas fora deste intervalo ou com casas decimais.
47. Quando um jogo não tem imagem, ou ela não carrega, o sistema deve mostrar no cartão, na biblioteca e na ficha, um botão para juntar uma. Na ficha, a imagem do dono pode ser trocada.
48. O sistema deve aceitar imagens JPG, PNG ou WebP até 5 MB, reconhecidas pelos primeiros bytes, e recusar o resto com o motivo. A imagem do dono ganha à do catálogo, só ele a recebe e conta para a sua quota, junto com os saves.
49. Quando a imagem é trocada, o jogo é removido ou a conta é apagada, o sistema deve apagar o ficheiro.

### Zona de contacto

69. Quando uma pessoa com sessão envia uma mensagem válida em `/contact` (assunto, 10 a 2000 caracteres e, num save que não funciona, o jogo), o sistema deve enviar um email para o endereço do projeto, com o email da pessoa como resposta. Nada fica guardado na base de dados.
70. Se a pessoa não autorizar, então o sistema nunca deve anexar o save. Com autorização, o save vai comprimido em gzip e, descomprimido, é igual ao original. A autorização vem desligada, volta a desligada quando muda o assunto, o jogo ou a versão, e mostra o nome e o tamanho do ficheiro e para que serve.
71. Se o save ou o jogo for de outra pessoa ou não existir, então o sistema deve responder 404 e não enviar nada.
72. O sistema não deve deixar que HTML ou mudanças de linha na mensagem, no título do jogo ou no nome do ficheiro alterem o email.
73. Se o save passar de 15 MB depois de comprimido, então o sistema não deve enviar nada e o site deve avisar. A mensagem só segue sem o save depois de a pessoa o confirmar. No máximo dois envios com anexo correm ao mesmo tempo no servidor; quem não tiver lugar em 5 segundos recebe 503 e não gasta o limite.
74. Se o email falhar ou demorar mais de 50 segundos, então o sistema deve responder com um erro e o site deve manter o texto. O site só diz que a mensagem não foi enviada quando isso é certo; sem resposta, com 502 ou 504, ou com o prazo esgotado, diz que não conseguiu confirmar o envio e que a mensagem pode já ter seguido.
75. O sistema deve aceitar no máximo 3 mensagens por minuto e 10 em 24 horas de cada conta, contando também os envios falhados, e responder 429 com uma mensagem clara. Com o limite diário esgotado, não abre nem comprime o save.
76. Nos saves sem leitor, e só nesses, a ficha do jogo deve ter o botão "Avisar que não funciona", que abre a página com o jogo e a versão preenchidos. O preenchimento não muda um assunto já escolhido pela pessoa, "Tentar de novo" mantém a versão e o envio espera pela leitura das versões.
77. A página deve existir em português e inglês, caber em 320 px e funcionar com teclado e leitor de ecrã.
78. A leitura automática deve conhecer também: `ever` e `alltime` (valor de sempre), `made` em moedas, ouro, dinheiro e experiência, `crafts`, as mãos jogadas (`handsPlayed`, `totalHands`) e os recomeços (`rebirths`, `prestiges`, `ascensions`, `prestigeLevel`). `this`, `run` e `current` continuam desconhecidas no nome de um contador, mas `run`, `runs` e `highest` num nível acima recusam tudo o que está por baixo, também totais, porque eram de uma só partida ou de uma marca.
79. Para a mesma medida, devem valer por esta ordem: o nome com `ever`, `alltime` ou `lifetime`; o de sempre só com `enemy`; o normal; as formas novas de conceitos antigos (`crafts`, `made`), primeiro as de sempre, que assim nunca anulam o que já se lia; e o que só conta sem total (`enemiesKilled`). O grau conta também as palavras do nome de cima quando este completa o nome. Valores diferentes no mesmo grau recusam a medida, sem descer ao grau seguinte. Isto altera os critérios 62 e 63.
80. O nível (`level`, `playerLevel`, `characterLevel`, `heroLevel`, `accountLevel`) deve contar quando é inteiro, de 1 a 1000, e está na raiz ou só debaixo de `value`, `data`, `gameData`, `save`, `saveData`, `player`, `playerData`, `character`, `hero`, `profile` ou `stats` (no XML, a raiz não conta e a etiqueta tem de ser um destes nomes; só em `dict` e `object` é que decide a chave ou o atributo `name`, e uma raiz `array` é uma lista). Dentro de uma lista é recusado e dois níveis diferentes são ambíguos.
81. As melhores marcas (`highest` ou `best`, ou `max` com `reached`, `cleared`, `beaten`, `survived` ou `completed`) de vaga, ronda, piso, fase, nível, pontuação e combo devem ter medidas próprias, sem entrar em nenhum total. Vale o maior. `maxWave` sozinho é um limite e é recusado. Isto altera o critério 62 quanto a máximos e recordes.
82. Uma lista com uma ação (`unlocked`, `discovered`, `collected`, `visited`, `explored`, `found`, `completed`, `cleared`) e uma coisa conhecida no nome deve dar quantas entradas diferentes tem (textos, números, `true` ou objetos com `id` ou `name`; num objeto só de booleanos, os `true`). No Easy Save, o `id` ou `name` do próprio objeto vale antes do `value`. Listas misturadas ou com outras listas são recusadas, `achievements` fica de fora e nenhum texto da lista sai do leitor. Só em JSON.
83. Em JSON, um texto só com algarismos (até 13) deve contar como número, o `value` de um objeto do Easy Save 3 (primeiro campo `__type`) deve ficar com o nome e a posição do objeto, e, quando o JSON normal recusa, devem aceitar-se chaves sem aspas, vírgula final, comentários, `NaN` e `Infinity` (que não contam) e um objeto com um só texto sem chave. O que não feche corretamente é recusado por inteiro, com os limites do critério 64; o que a reescrita acrescenta conta para os 32 MB.
84. O nível, as marcas e as coleções devem ter metas fixas: nível e marcas de vaga, ronda, piso, fase e nível até 100 (lendária); combo até 500 (lendária); pontuação até 1 000 000 000 (única); coleções até 40 (difícil). O site mostra cada uma com nome próprio em português e inglês. Os saves já guardados são relidos, os conjuntos só ganham conquistas e um valor que desce não tira nenhuma.
85. A leitura automática deve abrir os saves do Unreal Engine 4 e 5 até à 5.3 (GVAS, versões 2 e 3 do save), também dentro de gzip, zlib e Base64, com as mesmas regras dos outros formatos: o mesmo conteúdo dá as mesmas medidas que em JSON. A 5.4 em diante, os saves cifrados ou com compressão própria do jogo e o XOR à volta de GVAS ficam como "leitor em falta".
86. No GVAS, contam os números, os booleanos, os textos e as enumerações (de `EKind::Boss` fica `Boss`), os objetos, as listas e os mapas, e o sufixo dos nomes de Blueprint é retirado. O `::` só é cortado em enumerações e em chaves de mapa do tipo Enum. Um nome que no mesmo bloco apareça com índice diferente de 0 (array estático) não dá medidas; se só o elemento 0 foi gravado, não se distingue de um valor normal (limitação aceite). Um Array ou Set de Byte numérico é sempre saltado, também com nome de coleção (os bytes de enumeração contam e uma lista vazia vale 0), e num Array ou Set de Name o texto `None` é uma posição vazia. A versão UE5 aceite vai de 1000 a 1010. Uma struct binária, um tipo desconhecido ou uma lista ou mapa que não bata certo é saltada sem impedir o resto; um erro nas propriedades da raiz recusa o ficheiro. Nada é desserializado para tipos e nenhum texto sai do leitor.
87. As pessoas (`npcs`, `npc` ou `people` com `visited`, `met`, `found` ou `discovered`) são uma coleção nova. `seen` e `read` só contam com documentos, com o grau das formas novas (critério 79) para nunca anularem `foundNotes` ou `discoveredBooks`, e `cached` num nível acima recusa tudo o que está por baixo, em todos os formatos. Os saves já guardados são relidos e os conjuntos só ganham conquistas.
88. Quando a app de um PC pede ligação, o sistema deve dar-lhe um código válido por 10 minutos, e o PC só deve ficar ligado depois de a pessoa, com sessão, o confirmar no site. A chave é entregue uma única vez.
89. O perfil deve mostrar os PCs ligados e permitir desligar cada um. Um PC desligado, com 90 dias sem uso, de uma conta desativada ou anterior a uma mudança de palavra-passe deve ser recusado.
90. A chave de um PC só deve dar acesso à biblioteca da própria pessoa e ao que a app precisa: ler a biblioteca, o progresso, o catálogo e o espaço usado; juntar, mudar e remover jogos (estado, cor, imagem, review, horas e fonte das horas); enviar, descarregar e apagar saves; enviar sessões, mensagens de contacto e o total de horas das lojas (também o que a Steam contou nos jogos juntados por fora), e retirar as horas da Epic; enviar o que o registo de um jogo diz que foi ganho (critério 184); ver a ligação à Steam, pedir a releitura, listar e importar os jogos de lá e escolher o jogo da Steam de uma ficha; e ver os PCs ligados e desligar-se a si próprio. Qualquer outro pedido deve ser recusado.
91. Quando recebe jogos instalados, o sistema deve dizer quais já estão na biblioteca e quais o catálogo reconhece sem dúvida (pelo número da Steam ou por um único título igual), sem juntar nada.
92. Quando junta jogos instalados, o sistema não deve repetir os que já lá estão nem mudar horas que já contam, mesmo que o pedido seja repetido.
93. Quando recebe uma sessão de jogo, o sistema deve somar o tempo a partir das horas que já contavam e atualizar as conquistas de horas, dizendo quais foram ganhas.
94. A mesma sessão, enviada várias vezes, fora de ordem ou ao mesmo tempo, deve contar uma só vez.
95. O mesmo tempo nunca deve contar na Steam e na app. Se não for possível saber se a Steam ou as horas escritas à mão já o incluem, o sistema deve contar a menos.
96. Horas escritas à mão ou de um ficheiro devem ser o novo ponto de partida das sessões seguintes. Se a pessoa voltar a escolher a Steam, essa escolha deve manter-se.
97. Ao desligar a Steam, as horas que vieram dela devem sair também da fonte da app, e ficam só as das sessões.
98. Ao abrir pela primeira vez, a app para PC deve deixar escolher o idioma e o nome do PC e ligá-lo à conta com um código confirmado no site, sem nunca pedir a palavra-passe.
99. A app deve procurar jogos instalados em todos os discos ligados, da Steam, Epic, GOG, EA, Ubisoft, Riot, Rockstar, Xbox e Heroic, e nas pastas que a pessoa indicar, e também jogos em pastas fora das lojas (critério 122), só lendo ficheiros. Um ficheiro ilegível não deve parar a procura. Encontra também o Minecraft: Java Edition dos launchers oficial, Modrinth, Prism e CurseForge (critério 147).
100. O mesmo jogo encontrado em vários sítios deve aparecer uma só vez, e programas que não são jogos devem ficar de fora, numa lista que se pode ver.
101. Os jogos reconhecidos sem dúvida devem entrar logo na biblioteca, com as horas que o PC conhecer. Os outros só devem entrar depois de a pessoa escolher, com o ano a distinguir os que têm o mesmo nome. Jogos com fichas diferentes no catálogo são jogos diferentes, mesmo com o nome igual, e o segundo entra com o ano no título.
102. Se um PC não souber as horas de um jogo, a app deve dizê-lo, sem inventar um valor.
103. A app não deve enviar nenhum save na importação, e deve dizê-lo.
104. Repetir a procura não deve repetir jogos nem voltar a perguntar o que já foi decidido. Um disco desligado não deve tirar nada, e um disco ligado depois deve ser procurado.
105. Sem ligação ao site, a app deve guardar o que encontrou e enviá-lo quando a ligação voltar.
106. A chave do PC deve ficar guardada pelo sistema, ir só para o endereço a que pertence e nunca aparecer em registos. Fora do próprio PC, só deve ser usada por `https`. Se o PC for desligado no site, a app deve apagá-la e pedir nova ligação.
107. A app deve ficar na bandeja ao fechar a janela, ter uma só instância aberta e existir em português e inglês, em tema claro e escuro.
108. Com a app aberta, abrir e fechar um jogo deve somar o tempo jogado às horas dele uma só vez, mesmo com reenvio, falha de rede ou app reiniciada.
109. O tempo com o PC suspenso, com a app fechada ou em pausa não deve contar.
110. Quando um jogo fecha, a app só deve enviar um save sem perguntar se a pessoa já o escolheu para esse jogo, ou se houver um único ficheiro possível, com sinal de save, numa pasta só desse jogo. No Minecraft não há escolha de save: seguem as estatísticas dos mundos que mudaram (critérios 150 e 151).
111. Se houver dúvida sobre o save, a app deve perguntar uma só vez, sem interromper, e guardar a resposta, incluindo "este jogo não guarda saves neste PC". Nada deve ser enviado até à resposta, que pode ser mudada depois. No Minecraft a única pergunta é qual é o jogador da pessoa (critério 151).
112. A app deve enviar o save como estava quando o jogo fechou, mesmo que a ligação só volte mais tarde. O mesmo conteúdo não deve criar duas versões no site. No Minecraft isto vale para cada mundo. Um save escolhido com mais de 50 MB não é enviado: é copiado no PC e só as horas seguem (critério 153).
113. Quando um save é recusado, a app deve dizer porquê e continuar com o resto. Um save grande demais para o site não é um erro.
114. O que ficou por enviar de uma ligação anterior nunca deve seguir para uma conta ligada depois sem a pessoa o confirmar. As cópias completas, que nunca saem do PC, ficam quando se desliga o PC ou se muda de conta (critério 157).
115. Depois de fechar um jogo, a app deve mostrar um só aviso com as conquistas ganhas, que se pode desligar. Nunca deve mostrar nada com um jogo aberto. O relatório de uma sessão de Minecraft espera por todos os mundos.
116. A app só deve ver que programas estão abertos e onde estão. No Linux lê a linha de comandos dos programas abertos, para reconhecer jogos da Steam, do Proton, do Wine e o Minecraft, e a pasta onde trabalham os programas em Java; no Windows lê só a linha de comandos dos programas em Java. O que lê fica só na memória enquanto o programa está aberto e nada disso é guardado nem enviado. A chave de sessão do Minecraft deve ser descartada logo na leitura, e de um programa Java só fica o que diz a pasta do jogo. Nunca deve ler a memória dos programas, nem escrever nas pastas dos jogos.
117. Quando chega tempo novo de um jogo da Steam, com a conta ligada, o site deve voltar a ler as conquistas oficiais desse jogo, no máximo de 10 em 10 minutos. As ganhas no fim da sessão não devem esperar pela releitura seguinte da conta.
118. A app deve mostrar a biblioteca da conta com os mesmos cartões, dados, pesquisa, filtros e ordem do site. Cada jogo abre uma ficha com as conquistas, os saves, as horas e os detalhes, onde se muda o mesmo que no site (critérios 139 a 141). O que mudar no site aparece ao voltar à janela da app, e um jogo removido lá sai também dos cartões. Os textos que o site esconde de uma conquista secreta da Steam também ficam escondidos.
119. Só os jogos deste PC devem ter, na capa, o acesso às opções da app (como o save e o jogo aberto).
120. A app deve mostrar as conquistas gerais e as medalhas como o site, e o nome da conta, o nível e a barra de XP, com o perfil a abrir no navegador e as opções de abrir o contacto e de desligar o PC. A primeira página deve ficar ao centro em qualquer largura de janela.
121. Sem ligação, a app deve mostrar a biblioteca, as conquistas e o nível lidos da última vez, com a data, e as fichas já abertas. Essa cópia só pode ser lida pela pessoa e deve ser apagada ao desligar o PC ou ao mudar de conta.
122. A app deve procurar jogos fora das lojas: nas pastas da raiz de cada disco e nas que estão dentro delas, com um programa até 3 níveis. Nos Programas e na pasta pessoal só contam pastas com sinal de um motor de jogo. As pastas do sistema, das lojas e de outros utilizadores ficam de fora, e um jogo de loja não se repete.
123. Um jogo encontrado fora das lojas deve ficar por validar. Até a pessoa confirmar, o nome não sai do PC, não contam horas e os saves não são seguidos. Os que já estavam na biblioteca ficam.
124. A pessoa deve poder confirmar vários de uma vez, corrigindo o nome, ou dizer que não é um jogo. O recusado não volta a ser perguntado e pode ser recuperado na lista dos ignorados.
125. A chave do PC só deve dar o acesso do critério 90. Nunca o email, a palavra-passe, o número da conta da Steam, as contas Google ou GitHub, ligar ou desligar a Steam, ligar ou desligar outro PC, ou desativar a conta.
126. A app para PC só deve ler a sessão do Heroic e contactar a Epic depois de a pessoa confirmar que quer ligar a Epic. A leitura nunca altera os ficheiros do Heroic.
127. Com a Epic ligada, um jogo da Epic deve mostrar o total da conta, somado ao do Heroic quando a versão dele é anterior à 3, na fonte "Epic". A app lê ao ligar, ao abrir, depois de fechar um jogo, depois de juntar jogos e a pedido, no máximo de 10 em 10 minutos.
128. O mesmo tempo nunca deve contar duas vezes, com pedidos repetidos, fora de ordem, simultâneos ou de dois PCs, com a app reiniciada ou com o Heroic 3: o resultado é o do total mais alto enviado uma vez, e o total de uma loja nunca é somado ao que a app contou. Vale também para os dois totais do critério 165.
129. Um total mais baixo, ou uma falha da Epic, nunca deve baixar as horas. Se falhar, ficam as últimas, com a data e o motivo, e com a sessão expirada a app pede para abrir o Heroic.
130. Com a app aberta, a sessão é contada pela app, mesmo que o Heroic seja fechado a meio. Ao abrir, se o total de uma plataforma for maior, as horas sobem para esse total, também as da app que ainda não seguiam a Steam numa ficha sem horas escritas. O total do Heroic nos jogos de fora da Epic e os totais do critério 165 não têm fonte própria e só fazem subir as horas da app.
131. Horas escritas à mão ou de um ficheiro nunca devem ser substituídas por um total de loja, até a pessoa escolher outra fonte. Numa ficha com essas horas, nenhuma loja muda as que contam enquanto a fonte escolhida for a escrita, a do ficheiro ou a app; se a pessoa escolheu a Steam ou a Epic, a escolha só passa entre as duas.
132. A app deve listar os jogos da conta da Epic com nome conhecido e tempo jogado, para juntar vários de uma vez, sem repetir os que já existem nem mudar as horas deles, e sem adivinhar um nome que sirva a mais do que um jogo do catálogo.
133. A sessão da Epic nunca deve aparecer em registos, em ficheiros da app ou em pedidos ao GameSphere.
134. Ao desligar a Epic, as horas que vieram dela devem sair, também da fonte da app, e ficam as sessões contadas pela app e, numa ficha sem horas escritas, as horas da Steam que ainda existam (e, ao desligar a Steam, as da Epic). A app deve enviar logo a seguir o tempo contado pelo Heroic, que é dele e fica. A ligação à Epic é de cada PC: se outro PC também a tiver ligada, é preciso desligá-la lá, senão as horas voltam.
135. As conquistas de horas, o XP e o nível devem acompanhar o total que conta.
136. Ao fechar um jogo do Heroic, o save que mudou deve ser procurado na pasta de Windows desse jogo, com Wine e com Proton, para jogos da Epic, GOG, Amazon e juntados à mão, com ou sem a Epic ligada.
137. Numa pasta partilhada por vários jogos, a app só deve ver as pastas com o nome do jogo e perguntar sempre antes de enviar. O save de outro jogo nunca é enviado sozinho.
138. Uma configuração do Heroic em falta, estragada ou a apontar para uma pasta que não existe não deve impedir as outras procuras.

139. Quando a pessoa muda na app o estado, a cor, a imagem, a review, as horas, a fonte das horas ou o jogo da Steam de uma ficha, a app deve guardar no site e mostrar logo a resposta. Sem ligação, não deixa mudar e diz porquê. Se falhar, então volta ao anterior, diz o motivo e mantém o que foi escrito. Quando a resposta do site se perde, não diz que nada mudou nem que ficou feito: volta a ler o site e, se não conseguir saber, di-lo.
140. A app deve pedir confirmação antes de remover um jogo. Um jogo removido na app não volta a ser juntado sozinho, mesmo que esteja instalado ou só seja instalado depois, também noutra loja; se estiver neste PC, aparece nos ignorados, com "Juntar de novo". Juntá-lo à mão, pela Steam ou pela lista da Epic volta a contá-lo.
141. A app deve mostrar o espaço usado, enviar um save escolhido pela pessoa (até 50 MB), com o progresso, descarregar uma versão para um ficheiro que a pessoa escolhe, nunca por cima do save do jogo nem dentro das pastas dele, e apagar uma versão depois de confirmar.
142. O sistema deve aceitar no máximo 30 remoções por minuto (jogos e versões de saves, juntos) e 30 descargas de saves por minuto de cada pessoa, contando o site e os PCs, e responder 429 ao que passar.
143. A app deve juntar um jogo procurado no catálogo, com os mesmos dados do site, ou escrito à mão quando não o encontra, e dizer quando já está na biblioteca.
144. Com a Steam ligada, a app deve atualizar as horas, listar os jogos da conta e juntar os escolhidos, até 100 por pedido. Ligar, trocar ou desligar a conta só se faz no site.
145. A app deve enviar mensagens de contacto com as regras do site (critérios 69 a 75): a autorização do save começa desligada e o texto fica quando o envio falha.
146. A app deve listar os PCs ligados e deixar desligar só o próprio; os outros desligam-se no site.

### Minecraft e cópias completas

147. A app deve encontrar o Minecraft: Java Edition do launcher oficial, do Modrinth, do Prism e do CurseForge como um só jogo. O Bedrock e os launchers não são este jogo, e uma pasta de um launcher ou de uma instância nunca deve aparecer como jogo por validar.
148. A app só deve considerar o Minecraft aberto quando um programa Java está numa pasta de jogo conhecida. Várias janelas ou launchers ao mesmo tempo são uma só sessão, e o tempo conta uma vez.
149. Um mundo mudou quando o `level.dat` ou um ficheiro de estatísticas (em `stats` ou, desde o Minecraft 26.1, em `players/stats`) foi escrito desde o início da sessão. Jogar num servidor não muda nenhum mundo: contam as horas e nada é enviado nem copiado.
150. Depois de o jogo fechar e parar de escrever, a app deve enviar as estatísticas de cada mundo que mudou, com o nome do mundo. A fila deve guardar um envio por jogo e mundo.
151. Se num mundo tiverem mudado as estatísticas de vários jogadores e a app não souber quem é a pessoa, deve perguntar, uma pergunta de cada vez. A resposta serve para todos os mundos, e os nomes e identificadores dos jogadores nunca saem do PC.
152. A app nunca deve escrever numa pasta de jogo nem num mundo, também ao descarregar um save ou ao guardar uma cópia.
153. Ao fechar o jogo, a app deve copiar no PC cada mundo que mudou, inteiro, e o save escolhido de outro jogo quando mudou e passa de 50 MB.
154. Uma cópia só deve contar depois de fechada, relida e comparada com os ficheiros, sem nenhum ter mudado, aparecido ou desaparecido entretanto. Extraída, é igual ao original, com as pastas vazias. Uma ligação simbólica dentro do mundo faz a cópia falhar, e uma cópia interrompida nunca substitui uma boa.
155. As cópias são feitas uma de cada vez, com progresso. Abrir o jogo, fechar a app ou desligar o PC cancela a que está a ser feita. O que ficou por copiar é tentado de novo depois do fecho seguinte, ao abrir a app e ao mudar a pasta ou os limites, nunca com o jogo aberto.
156. Por omissão ficam 3 cópias de cada mundo ou ficheiro de save (dois saves do mesmo jogo contam em separado) e no máximo 10 GB, e a pessoa pode mudar os dois. Só depois de a nova estar verificada se apagam as que passam do número e, para caber, as mais antigas de quem tem mais de uma, nunca a única. Se mesmo assim não couber, ou o disco tiver menos livre que o tamanho e mais 500 MB, a nova é descartada e nada é apagado.
157. Desligar o PC, mudar de conta ou remover o jogo não apaga cópias. Os nomes dos mundos e das cópias ficam no PC, exceto o nome do mundo no nome do ficheiro de estatísticas. A pasta das cópias pode mudar, sem mexer nas já feitas, mas não pode ficar dentro de um mundo, de uma pasta de jogo ou da pasta temporária.
158. A pessoa deve poder abrir a pasta das cópias, guardar uma cópia noutro sítio e apagá-la depois de confirmar, com um aviso mais forte quando é a única. Uma pasta em falta não tira cópias da lista, e um ficheiro em falta é dito e pode ser tirado.

### Jogos juntados à Steam por fora

159. A app deve ler, de cada jogo que a pessoa juntou à Steam, o número que a Steam lhe deu e o programa. Sem esse número, o jogo é tratado como antes. Um jogo juntado é o que já se conhecia quando tem o mesmo número e o mesmo programa; ou o mesmo número e o mesmo nome, se o programa mudou de sítio. Uma entrada de uma versão anterior, que não tem número, é reconhecida pelo mesmo programa e o mesmo nome, ou só pelo programa quando este não é partilhado nem um lançador e há uma única entrada e um único jogo juntado com ele. Nunca só pelo programa nos outros casos, e nenhum jogo juntado encontrado é deixado de fora. Cada número é de um só jogo: quando passa para outro, o anterior fica com o resto dos seus dados. Um jogo juntado que muda de nome na Steam, com o mesmo número e programa, fica com o jogo que tinha. O mesmo jogo juntado em duas instalações da Steam é um só, com o maior tempo.
160. Um jogo juntado à Steam cujo programa está dentro da pasta de um jogo já encontrado (de qualquer loja ou pasta, menos o Minecraft; a pasta mais específica) é esse jogo, na mesma procura e nas seguintes, mesmo que o nome seja outro. O jogo conhecido mantém o nome, a loja, a pasta, as horas, o estado e as escolhas. Não se aplica a programas partilhados ou lançadores, a uma pasta que a pessoa recusou, nem quando há dois jogos juntados diferentes na mesma pasta (mesmo que com o mesmo programa) e nenhum é já o desse jogo. Uma pasta recusada com o mesmo nome também não recebe o jogo juntado, que é tratado como antes, e o resultado da procura mostra-os separados. Uma entrada que a pessoa confirmou e depois removeu não impede o jogo da pasta de ficar com o jogo juntado; sem esse jogo, não volta, mesmo com outro nome.
161. Uma entrada antiga desse jogo juntado à Steam que não está na biblioteca, que a pessoa não escolheu e que não tem sessão nem save por enviar sai da lista. As outras ficam como estão: nada da biblioteca é apagado nem junto sozinho. Uma pasta nova fora das lojas com o programa de um jogo da Steam juntado por fora que já está na biblioteca não é acrescentada.
162. Um jogo juntado à Steam com o nome de um jogo conhecido nunca troca a pasta desse jogo pelo programa.
163. A app deve contar, só na conta da Steam em uso e só enquanto o jogo está na lista dos juntados dessa conta com o mesmo número e o mesmo programa (um número que dois jogos tenham não envia nada), o tempo que a Steam contou no próprio jogo juntado (o maior entre o número com e sem sinal).
164. A app pode contar também o tempo que a Steam contou no jogo oficial que o programa diz ser, em `steam_appid.txt` (só algarismos, até 32 bytes), na pasta do programa ou até 3 acima, sem passar a pasta do jogo nem a raiz de um disco. O número 480 nunca conta, nem o de outro jogo deste PC, e, quando serve só para as horas, o número não é guardado nem passa a ser o jogo da Steam da ficha; fica na ficha quando a app envia conquistas desse jogo (critério 183).
165. Os dois totais seguem cada um por si, nos momentos e com o intervalo do critério 127, só quando mudam ou na primeira vez desde que a app abriu. O servidor só aceita o oficial quando o catálogo confirma que o número é o jogo da ficha. Uma recusa por esse motivo não é uma falha e não se repete até o tempo ou o número mudarem. Quando o catálogo não está disponível, ou o site não o tem, o servidor diz isso mesmo (`catalog_unavailable`, 503) e a app deixa os outros totais oficiais para a leitura seguinte, sem parar os restantes. Uma falha desta leitura não para a Epic nem o Heroic.
166. No Linux, os saves de um jogo juntado à Steam são procurados também na pasta de Windows que o Proton lhe dá, em cada biblioteca da Steam, menos quando o programa é partilhado ou um lançador. No Windows não muda nada.
167. A app envia ao GameSphere, por cada jogo da biblioteca juntado à Steam, o tempo contado e, só para o confirmar, o número da Steam. Nunca envia o número dado ao jogo juntado, o caminho do programa nem a conta. Para as conquistas de um jogo de fora da Steam, envia o que diz o critério 186.

### Pacotes, arranque com o sistema e atualizações

168. A app deve instalar-se em Windows e Linux (x64) sem .NET nem permissões de administrador. A versão é uma só e vê-se em Definições. Desinstalar em Windows nunca apaga os dados da app.
169. Cada versão da app é um GitHub Release com a etiqueta `desktop-v<versão>`, marcado como pre-release, com os mesmos ficheiros que passaram a prova de instalação. Publica-se só a pedido, a partir da `main`, e uma etiqueta que já exista faz falhar antes de publicar. Estas etiquetas não contam para as versões do site.
170. A app deve procurar uma versão nova sempre que abre, sem atrasar a janela, e quando a pessoa o pede. Sem ligação ao abrir não mostra erro, só a data da última procura; pedida à mão, diz o erro. Só se atualiza para uma versão mais nova.
171. Com uma versão nova, a app deve dizê-lo numa nota no topo, na bandeja e em Definições, com o que mudou quando a versão traz essas notas. Nunca descarrega nem instala sem a pessoa carregar em "Atualizar". "Mais tarde" esconde a nota até à próxima abertura. A nota de que há uma versão nova vem depois das de falta de ligação, de envios de uma ligação anterior e de pausa, e antes dos saves por escolher; as de descarregar, esperar e falhar, pedidas pela pessoa, passam à frente das outras. Um PC por ligar vê a mesma nota no ecrã de ligação.
172. A descarga mostra o progresso e pode ser cancelada. Uma falha de rede, falta de espaço ou um ficheiro diferente do publicado deixa a app na versão atual, diz o que houve e deixa tentar outra vez.
173. A app só deve reiniciar sem nenhum jogo aberto (confirmado nos processos, também em pausa ou sem ligação), sem um save por ler, uma cópia, um envio, uma procura, uma ligação à conta, uma troca de dados com o site, alterações a meio ou texto escrito por guardar (contacto, review, horas, juntar um jogo e nomes em Validar). Até lá diz porquê e deixa cancelar.
174. Antes de fechar para atualizar, a app confirma que pode substituir o ficheiro. Volta a abrir com a mesma pasta de dados e na bandeja se a janela estava escondida. Depois de atualizar, diz uma vez a versão nova; se a instalação falhar, abre na versão atual e di-lo.
175. Uma cópia não instalada mostra a versão, diz que não se atualiza sozinha e não procura.
176. Abrir com o sistema vem desligado. A app pergunta uma vez, depois de ligar o PC à conta e da primeira procura de jogos, sem se sobrepor a outra caixa; "Agora não" e Esc contam como resposta. Muda-se em Definições, que mostram o que o sistema tem. O que foi desligado fora da app não volta a ser ligado sozinho.
177. Aberta com o sistema, a app fica na bandeja sem mostrar a janela; sem bandeja, abre minimizada. Se já estiver aberta, não mostra a janela. Se o pacote mudar de sítio, a entrada é corrigida, e desinstalar em Windows retira-a. Só a app instalada, com a pasta de dados por omissão, abre com o sistema.

### Conquistas oficiais em jogos de fora da Steam

178. O sistema deve guardar em cada ficha se o jogo está na conta Steam (sim, não ou por saber), decidido só pela lista de jogos lida da conta. Uma leitura falhada, vazia ou privada não muda nada; as fichas por saber mostram o mesmo que antes.
179. Num jogo fora da conta, ou de uma pessoa sem Steam ligada, a lista oficial só aparece inteira depois de o registo local do jogo ter tido pelo menos uma conquista ganha. As que já foram ganhas aparecem sempre. Um jogo com uma ganha de origem Steam é tratado como jogo da conta (partilha familiar, devolvido ou grátis).
180. A mesma regra deve valer para a ficha, o cartão, os totais, o 100%, as conquistas gerais, as medalhas e as recentes. A lista oficial é lida com ou sem Steam ligada; sem chave da Steam no servidor, esta função não existe e o resto continua.
181. Cada conquista oficial ganha guarda a origem (Steam ou app). Se as duas a derem, conta uma vez, fica a data da Steam e passa a Steam. Um registo que desaparece, encolhe ou volta a zero nunca retira conquistas.
182. O 100% conta o que a pessoa vê: uma lista oficial que não é mostrada não conta para o 100% nem o impede. A lista é mostrada inteira ou não é mostrada.
183. O número da Steam enviado pela app só é aceite quando o catálogo confirma que é o jogo da ficha; uma ficha sem número fica com ele e um número que já lá esteja nunca é trocado. A ficha só fica com o número quando pelo menos uma conquista é aceite.
184. A app pode enviar até 500 conquistas por pedido (nome até 128 caracteres, data opcional), só para fichas da própria pessoa. Só contam nomes da lista oficial; data em falta, no futuro ou antes de 2003 passa a ser a do envio; repetir não paga duas vezes. Um nome vazio ou só com espaços é ignorado sem recusar os outros, e um item nulo faz recusar o pedido.
185. A app lê o número do `steam_appid.txt` e procura o registo só em `Users/Public/Documents/Steam/<um nível>/<número>/achievements.ini` e em `AppData/Roaming/<um nível>/<número>/achievements.ini` ou `.json`, no Windows ou no prefixo do jogo (Proton do atalho, Heroic), sem seguir ligações para fora. Um ficheiro estranho, cortado, em uso ou com mais de 1 MB não dá nada. O ficheiro do número é o da pasta do jogo; sem ele, a app procura-o junto dos programas do jogo enquanto está aberto, guarda o que encontrar no PC e esquece-o se o ficheiro desaparecer ou mudar. Só os jogos instalados pela própria Steam e o Minecraft ficam de fora. Uma chave repetida no JSON torna o ficheiro estranho.
186. A app lê ao fechar o jogo (depois do save) e ao abrir, envia cada registo uma vez em cada abertura e em cada nova ligação à conta, depois só quando muda, e nada em pausa ou sem ligação à conta. Só saem o número, os nomes internos e as datas; o caminho e o conteúdo não saem do PC nem vão para os registos. Só lê, nunca altera. Uma recusa por o número não ser o do jogo vale só até a app fechar. Um ficheiro estragado não impede os outros.
187. No site e na app, uma conquista de origem app diz "Detetada pela app", e a secção de um jogo fora da conta diz que o jogo não está na conta e que a app marca as conquistas com o registo do PC. Sem prova, a secção não existe. As escondidas continuam escondidas até serem ganhas. O aviso de conquista ganha é o das outras.

188. A leitura automática conta coisas diferentes de um grupo de um dicionário fechado (minijogos, bancos, poções, santuários, estátuas, murais, puzzles, estações e zonas) quando o save tem uma entrada verdadeira por coisa, como `Grupo.Coisa`, `Grupo.Coisa_Ação` ou `CoisaGrupoAção`, com `. _ : / -` a separar o grupo (um espaço não separa). As zonas só contam como concluídas e com a coisa antes. A coisa pode ter espaços, hífenes e letras de qualquer alfabeto; depois dela só vale uma ação conhecida. Estados, negações e quantidades (`not`, `locked`, `visible`, `all`, `skip` e semelhantes), ou um nível de tutorial, loja, avisos, definições ou de outras pessoas acima, recusam a marca. Na dúvida não conta. Se o save ou o conjunto já tem o contador `auto:puzzles` ou `auto:areas`, vale o contador. Uma leitura só com marcas abaixo do mínimo fica por ler ("nada contável") e não fixa o jogo. Descoberto e feito são medidas diferentes. Conta nomes distintos, até 500, e a medida só passa a existir num jogo com 2 ou mais. As metas são as da escala, sem sorteio, só até ao maior valor que alguém já provou nesse jogo; o conjunto cresce quando alguém chega mais longe e nunca encolhe. Os nomes não saem do leitor.
189. O capítulo mais avançado (`furthest`, `highest` ou `latest` com `chapter`, no topo do save) só dá uma impressão, com o jogo como sal. Dois campos diferentes, texto vazio, "None", um número ou mais de 300 caracteres não dão nada. Se o save tem o contador `auto:chapters`, vale o contador.
190. Um capítulo só fica passado com um save do mesmo nome de ficheiro e data mais recente. Sem data, com data mais de 5 minutos no futuro ou antes de 1990, o save nunca conta como avanço. Se um contador ou marca baixa ou desaparece, é um jogo novo no mesmo ficheiro e o capítulo é só o ponto de partida; também não há avanço quando a ordem conhecida diz que o novo vem antes do atual. Ficam no máximo 200 capítulos por ficha. As versões guardadas antes disto dão, quando muito, o capítulo de partida.
191. A ordem aprendida vale para quem a mostrou e, para os outros, quando duas pessoas a mostraram. Ligações que se contradizem deixam de valer; o que cada pessoa viu passar no próprio save mantém-se.
192. Há uma conquista por cada número de capítulos passados, até ao maior que alguém provou (máximo 40): 1 a 3 fácil, 4 a 7 média, 8 a 12 difícil, depois épica. O conjunto nunca encolhe.
193. Uma conquista gerada que a lista da Steam do jogo já pede (descrição visível que pede exatamente a mesma coisa e o mesmo número; nunca só pelo nome, nunca escondidas e nunca por "all") não aparece a quem vê essa lista, salvo se já ganha. Totais, cartão e medalhas usam a mesma regra.
194. Uma conta Admin ativa vê os jogos com saves por ler (nome do catálogo, motivo, número, tamanho médio e data), nunca quem os enviou, títulos escritos, nomes de ficheiro ou conteúdo, com uma linha por jogo (os de fora do catálogo sem título), e pode marcar "já vi" até o motivo mudar. Uma chave de PC não entra.
195. Uma medida que o site ou a app não conhecem aparece com um nome genérico, nunca com a chave. A app 0.1.0 publicada mostra a chave até ser atualizada.

196. A ligação ao Rocket League vem desligada. Ligar pede o jogo fechado, confirmado no momento (também em pausa), e uma caixa que diz o que muda. A app muda só `PacketSendRate` no ficheiro do jogo e, se existir e tiver a secção, no da pessoa, guarda uma cópia (fica só a mais recente de cada ficheiro), e desligar (também ao desligar o PC, ou quando o site o desliga) repõe o que estava. Se um ficheiro não puder ser reposto, ou a pasta dele não estiver presente (disco desligado), a app avisa, guarda a mudança por repor e mantém o botão de desligar; um ficheiro apagado de uma pasta presente é esquecido. Uma ligação ou ficheiro só de leitura não muda nada, e se a app não conseguir guardar a escolha também não.
197. Com a ligação ligada, sem pausa e o jogo fechado, a app volta a pôr a linha sozinha depois de uma atualização: ao abrir, ao retomar da pausa, ao fechar o jogo e em cada volta (5 segundos), nos ficheiros que contam e voltaram a 0 ou perderam a linha, com a mesma escrita, a mudança guardada antes, e o valor de antes a passar a ser o do ficheiro novo. Cada volta vê só a data e o tamanho; só lê o que mudou, e só escreve quando ficaram iguais em duas voltas seguidas. Com o jogo aberto não escreve: se a linha faltar e o jogo não estiver a enviar nada, diz que conta a partir da próxima vez que abrir. Se a escrita falhar, diz que não conseguiu, tenta de novo com intervalos crescentes até 5 minutos e mantém o botão de desligar; um disco ou pasta em falta não é falha. Se a linha voltar a faltar pouco depois de reposta, as reposições também se espaçam até 5 minutos, sem dizer que falhou. Um valor maior que 0 posto pela pessoa não é alterado.
198. A app só lê, em `127.0.0.1`, com o jogo aberto, o PC ligado à conta e sem pausa, e volta a tentar com intervalos crescentes até um minuto.
199. Conta uma partida com número em que a pessoa jogou e em que se sabe a equipa dela. Sair antes do fim (também fechar o jogo) conta como não ganha, com o que a pessoa fez até sair e marcada como tal; se voltar à mesma partida e a acabar, o fim fica no lugar dela. Não conta sair sem ter jogado, nem quando já havia vencedor e a app não viu o fim. Treinos, repetições (também as abertas no histórico de partidas) e ver como espectador não contam. Uma pausa ou fechar e abrir o jogo não perdem a pergunta nem uma partida já acabada; desligar a ligação esquece as duas. Os dados dos outros jogadores não se guardam nem se enviam.
200. Sem saber a conta, a app pergunta "Quem és tu?" no fim de uma partida; "Não sou eu" volta a perguntar na seguinte.
201. A partida conta uma vez, mesmo enviada várias. Sem ligação espera na fila e aparece como "1 partida".
202. Os totais escritos à mão têm uma data cada: conta o escrito mais as partidas depois dela; guardar de novo só muda a data dos que mudaram; apagar um campo volta às partidas.
203. As medidas `rl:*` têm metas fixas, não entram no limite de 40 medidas e não são apagadas com o jogo desconhecido. O que as partidas provam fica; o que só o escrito dá sai se o valor baixar.
204. A ficha mostra, no site e na app, os números, o que veio do escrito e das partidas e o formulário, sem pedir um save.
205. Remover o jogo apaga partidas e totais.

### Visual das conquistas de um jogo

206. Nenhuma conquista deve aparecer sem imagem, no site, na app ou no aviso: cada medida tem um símbolo próprio ou o da família, e uma medida desconhecida tem uma estrela. A imagem oficial da Steam só substitui o símbolo depois de carregar; se faltar ou falhar, fica o símbolo. As escondidas têm um cadeado.
207. O quadrado tem uma cor lisa por dificuldade e o símbolo branco, com um contorno fino só nas ganhas lendárias, únicas e God Gamer. As que faltam são cinzentas, também com imagem da Steam.
208. Cada medida tem nome e descrição próprios em português e inglês, iguais no site e na app, que usam o mesmo ficheiro. Com mais de uma meta dessa medida no jogo, o nome leva um numeral romano com a posição real da meta, dita pelo servidor. Sem essa posição não há numeral.
209. A lista mostra quantas foram ganhas, em número e percentagem (100% só com todas), as últimas, e os filtros todas, em progresso, concluídas e bloqueadas.
210. Primeiro aparecem as ganhas, das mais recentes para as mais antigas e, com a mesma data, da mais difícil para a mais fácil. Depois as que faltam, das mais próximas para as mais longe. Cada grupo mostra 12 e deixa pedir todas.
211. A lista deve ter estados próprios enquanto carrega, vazia, em erro (com nova tentativa) e sem ligação, com os últimos dados lidos.
212. A app mostra as últimas conquistas de todos os jogos, também sem ligação. O aviso diz o nome, a descrição, o XP e o símbolo de uma conquista; com várias, diz a mais difícil, quantas mais foram e o XP de todas.

### App leve e servidor a acordar

213. Com 70 jogos, a app na bandeja deve ocupar até 120 MB, somando o que o sistema pôs em disco, e menos de 0,5% de um núcleo; com a janela aberta, até 250 MB. Um minuto depois de fechar a janela volta à meta da bandeja.
214. Com a janela fechada, a janela e as imagens são libertadas e não só escondidas. Aberta com o sistema, a app não cria nenhuma. Ao reabrir mostra o mesmo ecrã, com o que estava escrito, no mesmo sítio e tamanho.
215. A memória não deve crescer sem parar ao longo de 8 horas com a app aberta.
216. Os ficheiros guardados pela versão 0.2.0 continuam a ser lidos, sem perder sessões nem saves por enviar.
217. Ao abrir, a app pede ao servidor que acorde antes de ler o resto, e pede outra vez quando volta a haver rede. O site faz o mesmo na primeira linha da página, também sem sessão. O pedido não leva chave nem sessão e não lê a base de dados.
218. Quando o servidor demora, não responde ou dá 502, 503 ou 504 sem código próprio, a app diz "O servidor está a acordar" e tenta aos 5, 10, 20 e 30 segundos e depois de 30 em 30, até 2 minutos. Só então diz que não há ligação e passa ao ritmo normal.
219. Enquanto o servidor acorda, só um pedido pergunta por ele; quando responde, o que esperava segue uma só vez. Uma falha que se repita com o servidor acordado segue o ritmo normal.
220. Nada espera pelo servidor: a biblioteca guardada aparece logo e um jogo aberto conta desde o primeiro segundo.

### App sem ligação

221. Na app, mudar o estado, a cor, a review, as horas escritas ou a fonte das horas de um jogo deve funcionar sem ligação: fica guardado no PC antes de ser pedido ao site, com a hora a que foi feito, e segue sozinho quando houver servidor.
222. Sessões, saves, partidas e mudanças à mão que esperam devem chegar ao site uma só vez, mesmo que a app seja desligada à bruta ou que uma resposta se perca. De uma sessão aberta perdem-se no máximo 30 segundos do que um fecho normal contaria.
223. A biblioteca e a página do jogo devem mostrar a mudança que ainda espera, também depois de reiniciar a app.
224. Se, entretanto, a mesma coisa foi mudada noutro sítio mais tarde, vence a mais recente. A app diz qual o jogo e o que não seguiu, e o aviso fica até a pessoa o fechar.
225. As horas escritas sem ligação devem dar o mesmo total qualquer que seja a ordem a que as sessões chegam: as que foram jogadas depois somam, as de antes não.
226. Um relógio do PC errado em mais de 10 segundos não deve decidir quem vence: a app acerta-o pela hora das respostas do site.
227. A app deve dizer quantas coisas esperam e desde quando: na biblioteca enquanto não há servidor, e sempre nas Definições.
228. O registo de conquistas de um jogo e as horas das lojas que não puderam seguir devem seguir quando houver ligação, também depois de reiniciar.
229. O que precisa do site para ser feito (capa, ficheiro de horas, escolha do jogo da Steam, totais do Rocket League, adicionar ou remover) deve dizê-lo e não prometer que segue.

## Funções do site e da app

| Função do site | Na app |
|---|---|
| Criar conta, entrar (também com Google ou GitHub), recuperar a palavra-passe ou a conta desativada | abre o site |
| Aprovar a ligação de um PC | abre o site |
| Biblioteca, pesquisa, filtros e ordem | na app |
| Juntar um jogo do catálogo ou à mão | na app |
| Identificar o jogo a partir de um save, ao adicionar | abre o site |
| Ficha: conquistas e detalhes do jogo | na app |
| Estado, cor, imagem e review | na app |
| Horas: fonte, horas escritas, ficheiro e jogo da Steam | na app |
| Saves: enviar, descarregar, apagar e espaço usado | na app |
| Remover um jogo | na app |
| Conquistas gerais, medalhas, nível e XP | na app |
| Perfil: conquistas recentes, melhores medalhas e jogos que ocupam mais espaço | abre o site |
| Steam: ver a ligação, atualizar e importar jogos | na app |
| Steam: ligar, trocar ou desligar a conta | abre o site |
| Contacto, também para um save que não funciona | na app |
| PCs ligados: ver e desligar o próprio | na app |
| PCs ligados: desligar outro | abre o site |
| Perfil: dados pessoais, email, palavra-passe e contas Google ou GitHub | abre o site |
| Desativar a conta | abre o site |
| Política de privacidade | abre o site |

O site não tem um botão para exportar os dados; a cópia pede-se como diz a política de privacidade.

## Regras aprovadas

- XP por conquista: fácil 50, média 100, difícil 250, épica 600, lendária 1200, única 2500, God Gamer 5000. God Gamer só existe nas conquistas gerais.
- Passar do nível `n` ao seguinte custa `200 + 50 × (n − 1)` XP. Toda a gente começa no nível 1.
- A mesma conquista conta uma vez para o XP, mesmo com o jogo repetido na biblioteca. Remover o jogo retira o XP dele.
- Os objetivos vêm de escalas fixas, nunca dos valores do save de alguém.
- As medalhas mostram prestígio e não dão XP. As conquistas gerais, de jogos e de horas, dão XP como as outras.
- Cada medalha tem oito níveis: bronze, prata, ouro, platina, diamante, épico, lendário e único. As medalhas e as suas metas estão em `GameSphere_backend/Features/Medals/Medal.cs`.
- Nas medalhas, um jogo repetido conta uma vez, com as horas mais altas. São calculadas a cada leitura, por isso podem descer quando se remove um jogo ou quando os dados do IGDB mudam.
- São 75 medalhas em 14 grupos. Os últimos sete grupos precisam dos dados do IGDB, guardados na coluna `Traits` do catálogo: géneros, temas, modos de jogo, perspetivas, séries, estúdios que desenvolveram o jogo, os países deles e a nota com o número de votos. Um jogo sem estes dados continua a contar para as outras medalhas.
- Uma série é uma coleção do IGDB. A medalha de fã conta os jogos da mesma coleção; a de colecionador conta as coleções com 2 jogos ou mais, e duas com exatamente os mesmos jogos teus contam uma vez, porque o IGDB põe séries dentro de outras.
- As medalhas de aclamados só contam jogos com 10 votos ou mais no IGDB, sem arredondar a nota.
- Todos os jogos têm conquistas de horas, tenham ou não leitor. As metas são 2, 5, 10, 30, 50, 80, 100, 150, 200, 500, 750, 1000, 2000 e 5000 horas. As de 2 e 5 horas só existem quando a última meta do jogo é no máximo 100 horas.
- Dificuldade das metas de horas: de 2 a 30 fácil, de 50 a 150 média, de 200 a 500 difícil, 750 e 1000 épica, 2000 lendária e 5000 única.
- Conquistas gerais por número de jogos (com 1 hora ou mais): 5 e 10 fáceis, 25 e 50 médias, 100 difícil, 200 e 300 épicas, 500 e 750 lendárias, 1000 e 2000 únicas, 5000 e 10000 God Gamer.
- Conquistas gerais por total de horas: 50 e 100 fáceis, 250 e 500 médias, 1000 e 2500 difíceis, 5000 e 10000 épicas, 20000 lendária, 50000 única, 100000 God Gamer.
- Conquistas gerais por jogos a 100% e por jogos dedicados (cada uma com as mesmas metas): 1 média, 3 e 5 difíceis, 10 épica, 25 lendária, 50 única, 100 God Gamer.
- Nível das conquistas gerais: nas metas fáceis, médias e difíceis vai de bronze a diamante pela ordem das metas; nas épicas, lendárias, únicas e God Gamer é o da dificuldade. Jogos: 5 bronze, 10 prata, 25 ouro, 50 platina, 100 diamante. Horas: 50 e 100 bronze, 250 prata, 500 ouro, 1000 platina, 2500 diamante. Jogos a 100% e dedicados: 1 bronze, 3 prata, 5 ouro, sem platina nem diamante.
- As medalhas de conquistas difíceis e de conquistas épicas contam também as dificuldades acima. A segunda chama-se "Épico".
- Ao desativar a conta, os dados mantêm-se durante os 30 dias de recuperação. Depois, os saves e a biblioteca são apagados e a conta fica anónima.

## Entregas da fase 1

1. Biblioteca, saves, horas por formulário e ficheiro, leitores de Dave the Diver e Minecraft, conquistas, XP e nível.
2. Steam, escolha entre horas divergentes, medalhas e Red Dead Redemption 2 (percentagem primeiro).

## Métricas de sucesso

| Métrica | Valor actual | Alvo |
|---|---|---|
| Jogos com leitor próprio | 0 | 3 |
| Conquistas por jogo com leitor próprio | 0 | Pelo menos 50 (10 no Red Dead Redemption 2 sem a chave do save, porque só se lê a percentagem) |
| Progresso igual ao do jogo, nos saves de teste | n/d | 100% |

## Pressupostos aprovados

- O registo continua aberto e tudo é privado por omissão.
- O limite é 50 MB por save, com as últimas 10 versões guardadas.
- Cada conta tem 1 GB, um valor guardado por conta que pode ser aumentado.
- No site envia-se só o save leve. No Minecraft é o ficheiro `.json` das estatísticas de cada mundo (`stats` ou `players/stats`); os mundos completos ficam na app para PC (Windows e Linux), no disco do PC. O telemóvel acede-lhes mais tarde, com a app móvel.
- A interface existe em português e inglês desde o início.
- A base de dados começa vazia, sem migrar contas da versão anterior.
- A tecnologia mantém-se: .NET, PostgreSQL e Vue.

## Limites conhecidos

- A app procura versões novas só nos 100 releases mais recentes do repositório.
- Se a pasta da biblioteca do Modrinth for mudada de sítio, a app não a encontra, porque não lê a base de dados dele.
- O site guarda as últimas 10 versões por jogo, partilhadas por todos os mundos. O progresso usa o melhor valor de cada medida entre as que existem.
- A versão estável da Steam não conta o tempo dos jogos juntados por fora (só a beta o faz). Sem ela, ficam as horas contadas pela app.
- Um jogo juntado à Steam sem número (`appid`) não dá horas nem é reconhecido pela pasta.
- O tempo que a Steam contou no jogo oficial só conta quando o catálogo confirma que é o mesmo jogo da ficha.
- O site recusa sessões com mais de 90 dias. Uma app mais tempo do que isso sem ligação perde as mais antigas.

## Riscos e dependências

- Nem todos os saves são legíveis. O critério 10 define as alternativas; o progresso nunca é inventado.
- Dave the Diver: confirmado em 21/12/2026 que o save é JSON ofuscado por XOR com uma chave fixa.
- Minecraft: as estatísticas de cada mundo são JSON.
- Red Dead Redemption 2: o título do save de PC é legível e traz a última missão, a percentagem e a data, mas não o capítulo; o resto está cifrado em blocos de 16 bytes. As estatísticas só são lidas com a chave, que é da Rockstar, circula em ferramentas públicas e fica numa variável privada do servidor (`RDR2_SAVE_KEY`), nunca no repositório. Antes de abrir o site a outras pessoas, um jurista deve confirmar o uso da chave. Sem chave, conta só a percentagem. Só se confirmaram títulos em português e inglês, e saves de PC.
- Atualizações dos jogos podem partir leitores: cada leitor tem testes com saves de exemplo sem dados pessoais.
- Um save pode ser editado. É aceitável enquanto tudo for privado; volta a ser avaliado com os perfis públicos.
- A Steam só devolve jogos, horas e conquistas de perfis públicos.
- Há programas que desbloqueiam conquistas na Steam. É aceitável enquanto tudo for privado; volta a ser avaliado com os perfis públicos.

## Perguntas em aberto

- Nenhuma nesta entrega. Antes de o site ganhar dinheiro, é preciso pedir a parceria ao IGDB (partner@igdb.com).

## Alterações

- 21/12/2026: versão inicial aprovada.
- 21/12/2026: com a aprovação do design, ficaram definidos o XP, a curva de níveis, a quota, as línguas, a divisão em entregas e o tratamento de saves pesados. O critério 13 passou a ter um máximo de 15 conquistas.
- 21/12/2026: acrescentado o critério 20 (remover um jogo) e o requisito, para as fases seguintes, de descarregar no telemóvel os saves guardados no PC enquanto este estiver ligado.
- 21/12/2026: definido o que cada leitor mede. Dave the Diver: peixes caçados, espécies, profundidade, melhor mergulho, missões, receitas, melhorias de receitas e zonas de fotografia; o ouro fica de fora, porque o save só tem o saldo atual. Minecraft: blocos, detritos antigos, fabrico, distância a pé, criaturas, saltos, mortes e tempo de jogo. JSON de jogos desconhecidos: só mortes, criaturas e saltos, quando o nome é claro e único. O formato Unreal do critério 10 fica por fazer até haver um jogo que precise dele.
- 21/12/2026: a pedido do dono, deixa de haver o máximo de 15 conquistas. O número depende da informação do jogo, e o conjunto é criado uma vez e partilhado por todos (critérios 13, 14, 21 e 22). Os leitores passaram a medir mais dados: 13 no Dave the Diver e 29 no Minecraft.
- 21/12/2026: confirmado o IGDB como catálogo. O uso não comercial é gratuito, e o FAQ oficial (https://api-docs.igdb.com/#faq) autoriza guardar os dados. O acordo da Twitch pede que a origem seja indicada (critério 23, a cumprir na interface). As capas são mostradas a partir do endereço do IGDB, sem guardar cópias, porque os direitos das imagens são dos editores dos jogos. As descrições existem só em inglês e o dono pode editá-las.
- 21/12/2026: definida a ligação à Steam (critérios 8 e 9). A pessoa entra no site da Steam, por isso ninguém liga uma conta que não é sua. As horas são lidas quando pede, quando junta um jogo e cerca de duas vezes por dia, para os jogos com o mesmo título ou para o jogo da Steam que escolher. Uma leitura automática nunca muda a fonte que já conta. Desligar apaga as horas que vieram da Steam.
- 21/12/2026: requisito do dono para a fase 2. O `.exe`, em segundo plano, deve detetar o jogo aberto e atualizar sozinho as horas e as conquistas, também nos jogos cujas horas vêm da Steam. O tempo de uma sessão nunca pode contar duas vezes, na Steam e no `.exe`; a especificação da fase 2 define como.
- 21/12/2026: a pedido do dono, o critério 24: quando o dono escolhe vários jogos da sua conta Steam, o sistema deve juntá-los à biblioteca de uma vez, com ficha, capa e horas, sem repetir os que já lá estão.
- 21/12/2026: requisito do dono para a fase 2. Os jogos de fora da Steam que a pessoa juntou à Steam não vêm na API da Steam, porque só existem no PC. O `.exe` deve detetá-los, deixar escolher vários de uma vez e guardar na conta os jogos e as horas.
- 21/12/2026: a pedido do dono, conquistas de horas para todos os jogos e conquistas gerais com XP (critérios 25 a 29, com ajustes aos critérios 2, 13, 14, 16, 17 e 21). Passam a guardar-se os tempos de jogo e os nomes dos DLC vindos do IGDB. As horas escritas à mão dão XP enquanto tudo for privado, a rever com os perfis públicos.
- 21/12/2026: decisão do dono: a escala de horas ganha a meta de 150 horas, de dificuldade média (média: 50, 80, 100 e 150), porque 200 horas é muito para jogos como Dave the Diver (2900 min com DLC de 360 min). Cada pessoa tem as horas sincronizadas sob o bloqueio do seu utilizador, e uma verificação ao arrancar e de hora a hora trata do que falhou.
- 22/12/2026: a pedido do dono, as medalhas passam de 11 com 3 níveis para 35 com 5, agrupadas em biblioteca, horas, dedicação, épocas, conquistas, saves e géneros (critério 18). Um jogo repetido passa a contar uma vez. A página mostra as que estão quase ganhas e permite filtrar, e o perfil mostra as melhores de grupos diferentes. As metas de bronze a ouro das 11 anteriores não mudam.
- 22/12/2026: a pedido do dono, mais 40 medalhas com dados do IGDB, num total de 75 em 14 grupos (critério 18): estilos, ambientes, companhia, perspetiva, séries, estúdios e aclamados. O catálogo passa a guardar esses dados numa coluna nova, e os jogos já guardados são preenchidos sozinhos.
- 22/12/2026: a pedido do dono, conquistas oficiais da Steam (critérios 30 a 34, com ajustes ao critério 16). Contam para o XP, o nível, as medalhas e o cartão do jogo, com o XP das outras conquistas. São lidas em segundo plano quando o jogo é ligado ou escolhido, quando as horas dele mudam, quando a pessoa pede e uma vez por semana. Esta entrega é a do servidor; a apresentação no site vem a seguir.
- 22/12/2026: apresentação das conquistas da Steam no site (critérios 35 a 38): secção própria na ficha, nome nas conquistas recentes, aviso ao trocar de jogo e jogos por ler no perfil. A pedido do dono, depois da revisão do servidor, os critérios 39 e 40: a atualização manual espera 10 minutos por jogo e nada da conta anterior é gravado.
- 22/12/2026: a pedido do dono, ficha do jogo (critérios 43 a 49). Os detalhes deixam de se poder editar (nome, data, géneros, descrição e ligação ao catálogo); o estado passa para o topo, com quatro estados novos; e há review privada e imagem própria, que conta para a quota de 1 GB.
- 22/12/2026: a pedido do dono, três dificuldades novas (lendária, única e God Gamer), percentagens da Steam e metas de horas reclassificadas uma vez (só sobem), metas lendárias e únicas nos dados sem máximo conhecido, mais metas gerais, dois tipos novos (jogos a 100% e jogos dedicados) e etiquetas de cor (critérios 13, 21, 31, 41 e 42). A medalha "Lendário" passa a "Épico".
- 22/12/2026: a pedido do dono, as conquistas gerais passam a chips como os das medalhas, e há níveis novos depois de diamante: épico, lendário e único, mais God Gamer nas gerais (critérios 18 e 50 a 53). Nenhuma meta nem XP das gerais muda, as metas das medalhas até diamante ficam iguais e as medalhas continuam sem dar XP. O critério 42 passa a valer para as conquistas de um jogo e a escala de dificuldades, porque as gerais mostram o nível.
- 22/12/2026: a pedido do dono, leitor do Red Dead Redemption 2 pela percentagem do jogo (critérios 54 a 56, com ajustes aos critérios 13 e 14: estas metas são fixas, sem sorteio). O capítulo fica de fora, porque não está no save. Uma ficha com o título do jogo, cujos saves tinham sido lidos como de um jogo desconhecido, aceita o save e troca as conquistas desses saves pelas do jogo; as horas e a Steam ficam (critério 22).
- 22/12/2026: a pedido do dono, conquistas pelas estatísticas do Red Dead Redemption 2 (critérios 57 a 60): 28 medidas e 266 conquistas, além das 10 da percentagem. O interior do save é decifrado com uma chave privada do servidor. Os conjuntos já criados recebem-nas pelo critério 21. Ficam de fora o Red Dead Online, as consolas, as estatísticas por espécie ou arma, os objetivos de missão, o dinheiro e a honra.
- 22/12/2026: a pedido do dono, leitura automática para os jogos sem leitor próprio (critérios 61 a 68, com ajustes aos critérios 10 e 13). Substitui a leitura de contadores em JSON. Ficam de fora os formatos binários de motores de jogo, as cifras fortes, SQLite, ZIP, saves acima de 8 MB e números sem nome.
- 23/12/2026: a pedido do dono, zona de contacto (critérios 69 a 77): quem tem conta avisa o dono de um save que não funciona, de um erro ou de uma sugestão, por email e com o save em anexo se autorizar. Os ecrãs do `.exe` e da app móvel, a conversa dentro do site e as mensagens de quem não tem conta ficam de fora.
- 23/12/2026: a pedido do dono, critérios 78 a 84 (leitor automático, PR 2A), para abrir saves reais que ficavam como "leitor em falta". Um número entre aspas no JSON passa a contar. Ficam para depois Unreal, BinaryFormatter, NBT, saves cifrados e listas em XML e INI.
- 23/12/2026: precisões do PR 2A depois da revisão (critérios 79 a 83), pela regra de que uma medida errada é pior do que uma em falta. Limitações aceites: uma marca dentro de uma lista de várias pessoas pode ser de outra; `{"kills":5,"totalKills":"9"}` e `{"lifetimeKills":9,"killsEver":8}` passam a ambíguos; listas diferentes da mesma coisa também.
- 23/12/2026: a pedido do dono, critérios 85 a 87 (leitor automático, PR 2B): saves do Unreal até à 5.3, pessoas como coleção, documentos vistos ou lidos e `cached` recusado. Ficam de fora a 5.4 em diante, os saves cifrados ou com compressão própria e os leitores para um jogo só.
- 23/12/2026: precisões do PR 2B depois da revisão (critérios 86 e 87): arrays estáticos, listas de bytes numéricos e posições vazias ficam sem medida, `::` só em enumerações, `seen` e `read` como formas novas e versão UE5 até 1010.
- 23/12/2026: aprovado o plano da app para PC (fase 2), para Windows e Linux e em quatro PRs: servidor e site, app, segundo plano, e cópias completas com pacotes. Critérios 88 a 97 para o primeiro. A pedido do dono, a primeira abertura junta os jogos instalados em todos os discos, o primeiro save é manual e, ao fechar um jogo, a app envia horas e save.
- 23/12/2026: precisões da app para PC depois da revisão (critérios 93 a 97): as horas da app são um ponto de partida com data mais o tempo jogado depois dela. O dono aceitou que possam ficar alguns minutos abaixo enquanto a Steam não tiver o tempo todo. As conquistas oficiais da Steam só contam para quem tem a conta ligada, mesmo que o jogo tenha sido juntado pela app com o número da Steam.
- 23/12/2026: aprovados pelo dono os ecrãs de ligar a conta e da primeira importação da app para PC, com o endereço do site à vista e o ano dos jogos com o mesmo nome (critérios 98 a 107). Ficam para os PRs seguintes detetar o jogo aberto, enviar horas e saves, avisos, cópias completas, contacto, arranque com o sistema e pacotes.
- 23/12/2026: aprovado pelo dono, no critério 101, que um jogo com o nome igual ao de outro já na biblioteca, mas com outra ficha no catálogo, entra como jogo novo (por exemplo "Prey (2017)"), em vez de ser juntado ao que lá estava.
- 24/12/2026: aprovado pelo dono o segundo plano da app para PC (critérios 108 a 117): horas, save e conquistas ao fechar um jogo, com pergunta quando houver dúvida sobre o save. O site relê as conquistas oficiais da Steam do jogo. O Minecraft, que a app ainda não encontra, fica para o PR seguinte, com as cópias completas. Em Windows, enquanto não houver instalador, o aviso é uma janela pequena da app.
- 24/12/2026: aprovado pelo dono o PR da biblioteca na app (critérios 118 a 125 e acerto do critério 99): biblioteca, ficha só para ver, conquistas gerais e medalhas, conta e nível, cópia para quando não há ligação, e jogos fora das lojas, que ficam por validar antes de qualquer nome sair do PC.
- 26/12/2026: aprovado pelo dono o PR das horas da Epic e dos saves do Heroic (critérios 126 a 138, com ajustes aos critérios 8, 90 e 125). A app lê as horas com a sessão do Heroic, sem pedir palavra-passe. O total de uma plataforma só faz subir as horas. Ficam de fora a EA, a Ubisoft, o login na Epic sem o Heroic, as conquistas da Epic e escrever horas na Epic.
- 28/12/2026: aprovado pelo dono que, ao desligar a Epic, a app envie logo o tempo contado pelo Heroic, em vez de esperar pela leitura seguinte (critério 134).
- 28/12/2026: aprovado pelo dono o PR da app com as funções do site (critérios 139 a 146, com ajustes aos critérios 90, 118, 120 e 125): mudar e remover jogos, saves, juntar jogos, Steam, contacto e PCs. Uma chave de PC passa a poder mudar e apagar a biblioteca e descarregar saves, com os limites do critério 142. Um jogo removido na app não volta a ser juntado sozinho; ligar ou desligar a Steam e desligar outros PCs só se faz no site. Uma mudança cuja resposta se perdeu é dita como não confirmada.
- 28/12/2026: aprovados pelo dono os ecrãs e as regras do Minecraft e das cópias completas (critérios 147 a 158, com ajustes aos critérios 99 e 110 a 116): 3 cópias por mundo ou save e 10 GB, que se podem mudar; sem espaço apaga as mais antigas mas nunca a única; saves com mais de 50 MB ficam no PC e só as horas seguem; mudar a pasta não mexe nas cópias já feitas. O arranque com o sistema e os pacotes ficam para o PR seguinte.
- 29/12/2026: aprovado pelo dono o PR dos jogos juntados à Steam por fora (critérios 159 a 167, com ajustes aos critérios 8, 90, 128 e 130): o jogo juntado à Steam que está na pasta de um jogo conhecido é o mesmo jogo, a app envia o tempo que a Steam contou e, no Linux, procura os saves na pasta do Proton.
- 30/12/2026: aprovados pelo dono os ecrãs e o contrato dos pacotes, do arranque com o sistema e das atualizações por dentro (critérios 168 a 177). Assinar a app, macOS, arm64, lojas, notificações nativas do Windows, entrada no menu do Linux e atualizar sem a pessoa carregar ficam de fora.
- 30/12/2026: aprovados os critérios 188 a 195 (coisas feitas, capítulos aprendidos a jogar, sem repetições com a Steam e lista do dono) e ajustados o 65 e o 67. No 83, um texto "true" ou "True" conta agora como marca (188).
- 31/12/2026: aprovados pelo dono o contrato e os ecrãs das conquistas do Rocket League (critérios 196 a 205).
- 31/12/2026: aprovado pelo dono que a app volta a pôr a linha do Rocket League sozinha depois de cada atualização do jogo, sem a pessoa fazer nada (critérios 196 e 197).
- 31/12/2026: decidido pelo dono, depois de jogar com a app de teste, que sair de uma partida antes do fim conta como derrota (critério 199).
- 31/12/2026: aprovado pelo dono o novo visual das conquistas de um jogo, no site e na app (critérios 206 a 212, com ajustes aos critérios 35, 36 e 42). Os símbolos são da Phosphor (licença MIT, junto do ficheiro). As conquistas gerais e as medalhas não mudam. O aviso por cima do jogo fica para a versão 0.3.0 da app.
- 02/01/2027: aprovado pelo dono, a 31/12/2026, o contrato da app leve e do servidor a acordar (critérios 213 a 220). Para cumprir as metas, a app passa a ser compilada para código nativo e, no Linux, é desenhada pelo processador. O modo sem ligação completo e o aviso por cima do jogo ficam para as entregas seguintes.
- 02/01/2027: critérios 221 a 229, do mesmo contrato: a app sem ligação. O site guarda a hora da última mudança do estado, da cor, da review e das horas, para saber qual é a mais recente.
