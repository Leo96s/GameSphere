export const UPDATED_AT = "2026-12-31"

type Section = { title: string; text?: string[]; items?: { name: string; text: string }[] }

/* What the code does today. Change it together with any change to the data that is kept or sent. */
export const POLICY: Record<"pt" | "en", Section[]> = {
  pt: [
    {
      title: "O que guardamos e para quê",
      text: ["Usamos estes dados só para te dar o serviço que pediste ao criar conta. Não os vendemos, não mostramos publicidade e não seguimos o que fazes noutros sites."],
      items: [
        { name: "Conta", text: "Nome, apelido, email e data de registo, para criares a conta e entrares. Da palavra-passe guardamos só uma versão que não permite lê-la." },
        { name: "Google ou GitHub", text: "Se entrares com um deles, recebemos o teu nome, email e um identificador da conta." },
        { name: "Steam", text: "Se ligares a tua conta, guardamos o identificador dela e, dos jogos que tens na biblioteca, as horas e as conquistas que já ganhaste, com a data. Lemos a lista dos teus jogos, mas não guardamos os outros. Nunca vemos a tua palavra-passe." },
        { name: "Biblioteca", text: "Jogos, horas, conquistas e medalhas, para te mostrar o teu progresso." },
        { name: "Epic", text: "Se ligares a Epic na app do PC, a app envia as horas que a tua conta da Epic tem nos jogos da tua biblioteca, e nos que escolheres juntar, e guardamo-las. Para as ler, a app usa no teu PC a sessão que o Heroic já tem, só depois de confirmares; a sessão não é guardada pela app nem enviada ao GameSphere, e nunca vemos a tua palavra-passe. A app envia também as horas que o Heroic contou nos jogos da tua biblioteca, com ou sem a Epic ligada; na Epic, podem vir somadas ao total da conta." },
        { name: "Rocket League", text: "Se ligares a app ao Rocket League (desligada de origem), a app muda uma linha em ficheiros de definições do jogo no teu PC, guarda uma cópia de cada um e repõe a linha como estava quando desligas a ligação ou o PC. Se uma atualização do jogo apagar a linha, a app volta a pô-la sozinha; se não conseguir, avisa-te e guarda a mudança para tentar outra vez. Lê as mensagens que o jogo dá neste PC e envia, de cada partida que jogas, a data, o resultado, se saíste antes do fim, o prolongamento, o número do modo, golos, remates, assistências, defesas, demolições, toques, pontos e os teus feitos, com um identificador que não permite saber qual foi a partida. Os nomes, contas e equipamentos dos outros jogadores são deitados fora na leitura. Se a app não souber a tua conta, mostra os nomes da partida para te escolheres, só em memória e só até responderes ou desligares a ligação; o identificador que escolhes fica só no teu PC. Os totais da carreira que escreveres ficam guardados com a data." },
        { name: "Jogos juntados à Steam", text: "Para os jogos que juntaste à Steam por fora e estão na tua biblioteca, a app do PC envia também o tempo que a Steam contou neles e, para confirmar qual é o jogo, o número dele na Steam. O número não é guardado quando serve só para as horas; fica na ficha quando a app envia conquistas desse jogo." },
        { name: "Conquistas em jogos fora da Steam", text: "Num jogo da tua biblioteca que não vem da Steam, a app do PC lê o registo de conquistas que o próprio jogo guarda no teu PC, sem o alterar. Envia o número do jogo na Steam, os nomes internos das conquistas já ganhas e as datas; o caminho e o resto do ficheiro nunca saem do PC. Guardamos essas conquistas, o número na ficha, e que o registo funcionou. O número vai ao IGDB, sem dizer quem és, para confirmar o jogo. Nada é enviado para a Steam." },
        { name: "PCs ligados", text: "Se ligares a app do GameSphere num PC, guardamos o nome dele, o sistema, quando o ligaste e o último uso, para o reconheceres e poderes desligá-lo." },
        { name: "App do PC", text: "De cada sessão de jogo que a app envia, guardamos quando começou e quanto durou, para contar as horas. A app envia também os títulos dos jogos instalados e, quando o PC os tem, o número da Steam e as horas de cada um, para os juntar à biblioteca; só guardamos os jogos que juntas. Enquanto está aberta, a app vê que programas estão a correr e onde estão, só para saber qual dos teus jogos está aberto: não lê a memória deles e não guarda nem envia nada sobre os outros. No Linux lê a linha de comandos dos programas abertos, para reconhecer jogos da Steam, do Proton, do Wine e o Minecraft (e, dos programas em Java, também a pasta onde trabalham); no Windows lê só a dos programas em Java. O que lê fica só na memória enquanto o programa está aberto, a chave de sessão do Minecraft é descartada logo na leitura e nada disso é guardado nem enviado. Quando fechas um jogo, envia o save que escolheste ou, se houver um único sem dúvida numa pasta só desse jogo, esse; na dúvida não envia nada até escolheres. No Minecraft envia as estatísticas do teu jogador em cada mundo que mudou, num ficheiro com o nome do mundo. Os mundos completos, e os saves com mais de 50 MB, são copiados para o teu PC e nunca saem dele; ficam mesmo que desligues o PC, até os apagares ou darem o lugar a cópias novas. Os nomes e identificadores dos jogadores de um mundo ficam no PC. Para encontrar os saves dos jogos do Heroic, a app lê no PC a configuração dele, sem a alterar. Os registos da app não têm nomes de programas, de mundos ou de jogadores, caminhos nem o conteúdo de ficheiros. Para mostrar a conta, também sem ligação, a app guarda no PC, só para o teu utilizador, o teu nome, a biblioteca, as conquistas, o nível e as fichas que abriste; apaga-os quando desligas o PC ou ligas outra conta. Os jogos que encontra fora das lojas ficam só no PC até confirmares que são jogos. Na app também podes mudar, juntar e remover jogos, saves e reviews, como no site: o que escolheres enviar, como um save, uma imagem ou um ficheiro de horas, segue para o GameSphere, e um save que descarregares fica no sítio que escolheres." },
        { name: "Saves", text: "Os ficheiros que envias, o nome deles e a data em que o ficheiro foi alterado no teu dispositivo. Para os capítulos, guardamos por cada ficha e ficheiro uma impressão do capítulo mais avançado, nunca o nome dele, para aprender em que ordem vêm. Um save pode trazer dados que o jogo lá pôs, como o identificador da tua conta de jogo." },
        { name: "Reviews e imagens", text: "A nota e o texto que escreves sobre um jogo, e a imagem que lhe juntas. Só tu os vês. Guardamos a imagem tal como a envias, com os dados que ela traga, como o local onde uma fotografia foi tirada." },
        { name: "Mensagens que nos envias", text: "Na página de contacto, no site ou na app do PC: o assunto, o texto, o teu email, para podermos responder, e, se for sobre um save, o jogo, a versão, o tamanho e o leitor. Se autorizares, vai também o ficheiro do save. Servem para corrigir o problema ou avaliar a ideia. Não ficam na base de dados do site." },
        { name: "Registos técnicos", text: "O servidor regista o endereço IP e a página pedida, para detetar falhas e abusos. Por agora, estes registos não têm um prazo fixo." },
      ],
    },
    {
      title: "Quem mais recebe dados",
      items: [
        { name: "IGDB", text: "Quando procuras um jogo, o nosso servidor envia o título, sem dizer quem és. As capas vêm diretamente do IGDB, que por isso vê o teu endereço IP. Os títulos e o número da Steam dos jogos instalados que a app do PC envia também vão ao IGDB, para os reconhecer, sem dizer de quem são. O número da Steam também vai quando importas jogos da Steam e quando a app do PC pede para confirmar o jogo a que pertence o tempo contado." },
        { name: "Google Firebase e GitHub", text: "Só tratam a tua entrada se escolheres entrar com Google ou GitHub. Estes serviços podem guardar dados fora da União Europeia." },
        { name: "Steam", text: "Só se ligares a conta. Entras no site da Steam, que é da Valve, nos Estados Unidos. Depois, o nosso servidor pede-lhe as tuas horas e conquistas com o identificador da tua conta. As horas são pedidas quando pedes, quando a app do PC pede, quando juntas um jogo e duas vezes por dia. As conquistas são pedidas quando pedes (salvo as de um jogo lido ou tentado há menos de 10 minutos), quando juntas ou escolhes um jogo, quando as horas dele mudam e uma vez por semana. Se uma leitura falhar, repetimos passada uma hora. As imagens das conquistas vêm diretamente de um servidor da Valve, que por isso vê o endereço IP de quem abre a página." },
        { name: "Epic Games", text: "Só se ligares a Epic na app do PC. É a app, no teu PC, que pede à Epic Games as horas da tua conta, com a sessão do Heroic, e que por isso lhe mostra o teu endereço IP. O nosso servidor não contacta a Epic." },
        { name: "GitHub (app do PC)", text: "A app do PC instalada contacta o GitHub sempre que abre, quando carregas em Procurar agora e quando descarregas uma versão nova. O GitHub vê por isso o teu endereço IP. Não enviamos dados da tua conta nem do teu PC." },
        { name: "Serviço de email", text: "Recebe o teu endereço e a mensagem quando te enviamos um código ou um aviso. As mensagens da página de contacto, com o save se o autorizares, chegam por este serviço ao email do projeto." },
      ],
    },
    {
      title: "Durante quanto tempo",
      text: [
        "Guardamos os teus dados enquanto tiveres conta. Podes apagar um save, uma review ou um jogo quando quiseres, e desaparecem logo. Ao mudares a imagem de um jogo, apagamos a anterior. Remover o jogo apaga também a review e a imagem.",
        "Uma mensagem da página de contacto fica no email do projeto até ser tratada. O save que juntares é apagado quando soubermos ler o formato. Para o apagarmos antes, pede-nos.",
        "Apagar a conta não apaga as mensagens de contacto que já recebemos nem o save que lhes foi junto. Podes pedir-nos para as apagar.",
        "Se desligares a Steam no perfil, apagamos logo o identificador, as horas e as conquistas que vieram de lá. Se escolheres outro jogo da Steam para uma ficha, apagamos as conquistas do anterior.",
        "Se desligares a Epic na app do PC, apagamos logo as horas que vieram da Epic; ficam as sessões que a app contou. Se tiveres a Epic ligada noutro PC, desliga-a também lá; senão, as horas voltam. Desligar só o PC não apaga horas.",
        "Podes desligar um PC no perfil quando quiseres: apagamos logo o nome, o sistema e o último uso, e os jogos e as horas ficam. Um PC sem uso há 90 dias, ou ligado antes de mudares a palavra-passe ou o email, perde o acesso e é apagado da mesma forma. As sessões de um jogo são apagadas quando o removes.",
        "Se desativares a conta, tens 30 dias para a recuperar. Depois apagamos o nome, o email, os jogos, os saves, as reviews, as imagens e os PCs ligados. Fica só um registo sem o teu nome, com a data em que a conta foi criada.",
        "Se entraste com Google ou GitHub, o registo no Firebase não é apagado automaticamente. Pede-nos para o apagar.",
      ],
    },
    {
      title: "O que fica no teu navegador",
      text: [
        "Usamos um único cookie, que te mantém dentro da conta e expira sozinho. O navegador guarda também o idioma, o tema e os dados do teu perfil, para a página abrir mais depressa.",
        "Se entrares com Google ou GitHub, o Firebase guarda a sua própria sessão no navegador. Não há cookies de publicidade nem de estatística.",
      ],
    },
    {
      title: "O que podes fazer",
      text: [
        "No perfil podes ver e corrigir os teus dados e desativar a conta. Na página de cada jogo podes descarregar e apagar os saves, mudar ou apagar a review e mudar a imagem.",
        "Podes também pedir-nos uma cópia dos teus dados, que os apaguemos ou que deixemos de os usar.",
        "Se achares que não tratámos bem os teus dados, podes apresentar queixa à Comissão Nacional de Proteção de Dados, em cnpd.pt.",
      ],
    },
  ],
  en: [
    {
      title: "What we keep and why",
      text: ["We only use this data to give you the service you asked for when you created an account. We do not sell it, show adverts or follow what you do on other sites."],
      items: [
        { name: "Account", text: "First name, last name, email and sign-up date, so you can create the account and sign in. For the password we only keep a version that cannot be read back." },
        { name: "Google or GitHub", text: "If you sign in with one of them, we receive your name, email and an account identifier." },
        { name: "Steam", text: "If you connect your account, we keep its identifier and, for the games in your library, the hours and the achievements you already have, with their date. We read the list of your games, but do not keep the others. We never see your password." },
        { name: "Library", text: "Games, hours, achievements and medals, to show you your progress." },
        { name: "Epic", text: "If you connect Epic in the PC app, the app sends the hours your Epic account has on the games in your library, and on the ones you choose to add, and we keep them. To read them, the app uses on your PC the session that Heroic already has, only after you confirm; the app does not store the session or send it to GameSphere, and we never see your password. The app also sends the hours that Heroic counted on the games in your library, with or without Epic connected; for Epic games they may come added to the total of the account." },
        { name: "Rocket League", text: "If you connect the app to Rocket League (off by default), the app changes one line in settings files of the game on your PC, keeps a copy of each and restores the line as it was when you turn it off or unlink the PC. If an update of the game removes the line, the app puts it back on its own; if it cannot, it tells you and keeps the change to try again. It reads the messages that the game gives on this PC and sends, of each match that you play, the date, the result, whether you left before the end, overtime, the number of the mode, goals, shots, assists, saves, demolitions, touches, points and your feats, with an identifier that does not tell which match it was. Names, accounts and equipment of other players are thrown away while reading. If the app does not know your account, it shows the names of the match for you to choose yourself, in memory only and only until you answer or turn the connection off; the identifier you choose stays only on your PC. Career totals that you type are kept with their date." },
        { name: "Games added to Steam", text: "For the games you added to Steam from outside it that are in your library, the PC app also sends the time that Steam counted for them and, to confirm which game it is, its Steam number. The number is not kept when it only serves the hours; it stays on the game page when the app sends achievements of that game." },
        { name: "Achievements of games outside Steam", text: "For a game of your library that does not come from Steam, the PC app reads the record of achievements that the game itself keeps on your PC, without changing it. It sends the Steam number of the game, the internal names of the achievements already earned and their dates; the path and the rest of the file never leave the PC. We keep those achievements, the number on the game page, and that the record worked. The number goes to IGDB, without saying who you are, to confirm the game. Nothing is sent to Steam." },
        { name: "Connected PCs", text: "If you connect the GameSphere app on a PC, we keep its name, system, when you connected it and when it was last used, so you can recognise it and disconnect it." },
        { name: "PC app", text: "For each play session the app sends, we keep when it started and how long it lasted, to count the hours. The app also sends the titles of the installed games and, when the PC has them, the Steam number and the hours of each one, to add them to your library; we only keep the games you add. While it is open, the app sees which programs are running and where they are, only to know which of your games is open: it does not read their memory, and it keeps and sends nothing about the others. On Linux it reads the command line of the open programs, to recognise games of Steam, Proton, Wine and Minecraft (and, of Java programs, also the folder they work in); on Windows it reads only that of Java programs. What it reads stays in memory only while the program is open, the session key of Minecraft is discarded as soon as it is read, and none of it is stored or sent. When you close a game, it sends the save you chose or, if there is a single one without doubt in a folder of that game only, that one; in case of doubt it sends nothing until you choose. For Minecraft it sends the statistics of your player in each world that changed, in a file with the name of the world. Full worlds, and saves over 50 MB, are copied to your PC and never leave it; they stay even if you disconnect the PC, until you delete them or they make room for new copies. The names and identifiers of the players of a world stay on the PC. To find the saves of Heroic games, the app reads its configuration on the PC, without changing it. The records of the app have no program, world or player names, paths or file contents. To show your account, also without a connection, the app keeps on the PC, for your user only, your name, your library, achievements, level and the game pages you opened; it deletes them when you disconnect the PC or connect another account. The games it finds outside the stores stay on the PC only, until you confirm that they are games. In the app you can also change, add and remove games, saves and reviews, as on the site: what you choose to send, such as a save, an image or a file of hours, goes to GameSphere, and a save you download stays where you choose." },
        { name: "Saves", text: "The files you send, their names and the date the file was changed on your device. For chapters, we keep for each game and file an impression of the furthest chapter, never its name, to learn the order in which they come. A save can hold data that the game put there, such as the identifier of your game account." },
        { name: "Reviews and images", text: "The score and text you write about a game, and the image you give it. Only you can see them. We keep the image as you send it, with any data it carries, such as the place where a photo was taken." },
        { name: "Messages you send us", text: "On the contact page, on the site or in the PC app: the subject, the text, your email, so we can answer, and, if it is about a save, the game, the version, the size and the reader. If you allow it, the save file goes too. We use them to fix the problem or consider the idea. They are not kept in the database of the site." },
        { name: "Technical records", text: "The server records the IP address and the page requested, to find failures and abuse. For now these records have no fixed time limit." },
      ],
    },
    {
      title: "Who else receives data",
      items: [
        { name: "IGDB", text: "When you search for a game, our server sends the title without saying who you are. Covers come straight from IGDB, which therefore sees your IP address. The titles and Steam numbers of installed games that the PC app sends also go to IGDB, to recognise them, without saying whose they are. The Steam number also goes when you import games from Steam and when the PC app asks to confirm which game some counted time belongs to." },
        { name: "Google Firebase and GitHub", text: "They only handle your sign-in if you choose to use Google or GitHub. These services may keep data outside the European Union." },
        { name: "Steam", text: "Only if you connect the account. You sign in on the Steam site, which belongs to Valve, in the United States. After that, our server asks it for your hours and achievements with your account identifier. Hours are asked for when you ask, when the PC app asks, when you add a game and twice a day. Achievements are asked for when you ask (except those of a game read or tried less than 10 minutes ago), when you add or choose a game, when its hours change and once a week. If a reading fails, we try again after an hour. The images of the achievements come straight from a server of Valve, which therefore sees the IP address of whoever opens the page." },
        { name: "Epic Games", text: "Only if you connect Epic in the PC app. It is the app, on your PC, that asks Epic Games for the hours of your account, with the session of Heroic, so Epic sees your IP address. Our server does not contact Epic." },
        { name: "GitHub (PC app)", text: "The installed PC app contacts GitHub every time it opens, when you press Check now and when you download a new version. GitHub therefore sees your IP address. We send no data of your account or of your PC." },
        { name: "Email service", text: "It receives your address and the message when we send you a code or a notice. Messages from the contact page, with the save if you allow it, reach the project mailbox through this service." },
      ],
    },
    {
      title: "For how long",
      text: [
        "We keep your data while you have an account. You can delete a save, a review or a game at any time, and they are gone at once. When you change the image of a game, we delete the previous one. Removing the game also deletes the review and the image.",
        "A message from the contact page stays in the project mailbox until it is dealt with. A save you attach is deleted once we can read its format. Ask us if you want it deleted before that.",
        "Deleting your account does not delete the contact messages we already received, or the save sent with them. You can ask us to delete them.",
        "If you disconnect Steam in your profile, we delete at once the identifier, the hours and the achievements that came from it. If you choose another Steam game for a game of your library, we delete the achievements of the previous one.",
        "If you disconnect Epic in the PC app, we delete at once the hours that came from Epic; the sessions the app counted stay. If Epic is connected on another PC too, disconnect it there as well; otherwise the hours come back. Disconnecting only the PC deletes no hours.",
        "You can disconnect a PC in your profile at any time: we delete its name, system and last use at once, and your games and hours stay. A PC not used for 90 days, or connected before you changed your password or email, loses access and is deleted in the same way. The sessions of a game are deleted when you remove it.",
        "If you deactivate your account, you have 30 days to recover it. After that we delete your name, email, games, saves, reviews, images and connected PCs. Only a record without your name stays, with the date the account was created.",
        "If you signed in with Google or GitHub, the Firebase record is not deleted automatically. Ask us to delete it.",
      ],
    },
    {
      title: "What stays in your browser",
      text: [
        "We use a single cookie, which keeps you signed in and expires on its own. The browser also keeps your language, theme and profile details, so pages open faster.",
        "If you sign in with Google or GitHub, Firebase keeps its own session in the browser. There are no advertising or statistics cookies.",
      ],
    },
    {
      title: "What you can do",
      text: [
        "In your profile you can see and correct your details and deactivate the account. On the page of each game you can download and delete your saves, change or delete the review and change the image.",
        "You can also ask us for a copy of your data, to delete it or to stop using it.",
        "If you think we have not treated your data properly, you can complain to the Portuguese data protection authority (CNPD), at cnpd.pt.",
      ],
    },
  ],
}
