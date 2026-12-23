export const UPDATED_AT = "2026-12-23"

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
        { name: "Saves", text: "Os ficheiros que envias e o nome deles. Um save pode trazer dados que o jogo lá pôs, como o identificador da tua conta de jogo." },
        { name: "Reviews e imagens", text: "A nota e o texto que escreves sobre um jogo, e a imagem que lhe juntas. Só tu os vês. Guardamos a imagem tal como a envias, com os dados que ela traga, como o local onde uma fotografia foi tirada." },
        { name: "Mensagens que nos envias", text: "Na página de contacto: o assunto, o texto, o teu email, para podermos responder, e, se for sobre um save, o jogo, a versão, o tamanho e o leitor. Se autorizares, vai também o ficheiro do save. Servem para corrigir o problema ou avaliar a ideia. Não ficam na base de dados do site." },
        { name: "Registos técnicos", text: "O servidor regista o endereço IP e a página pedida, para detetar falhas e abusos. Por agora, estes registos não têm um prazo fixo." },
      ],
    },
    {
      title: "Quem mais recebe dados",
      items: [
        { name: "IGDB", text: "Quando procuras um jogo, o nosso servidor envia o título, sem dizer quem és. As capas vêm diretamente do IGDB, que por isso vê o teu endereço IP." },
        { name: "Google Firebase e GitHub", text: "Só tratam a tua entrada se escolheres entrar com Google ou GitHub. Estes serviços podem guardar dados fora da União Europeia." },
        { name: "Steam", text: "Só se ligares a conta. Entras no site da Steam, que é da Valve, nos Estados Unidos. Depois, o nosso servidor pede-lhe as tuas horas e conquistas com o identificador da tua conta. As horas são pedidas quando pedes, quando juntas um jogo e duas vezes por dia. As conquistas são pedidas quando pedes (salvo as de um jogo lido ou tentado há menos de 10 minutos), quando juntas ou escolhes um jogo, quando as horas dele mudam e uma vez por semana. Se uma leitura falhar, repetimos passada uma hora. As imagens das conquistas vêm diretamente de um servidor da Valve, que por isso vê o endereço IP de quem abre a página." },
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
        "Se desativares a conta, tens 30 dias para a recuperar. Depois apagamos o nome, o email, os jogos, os saves, as reviews e as imagens. Fica só um registo sem o teu nome, com a data em que a conta foi criada.",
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
        { name: "Saves", text: "The files you send and their names. A save can hold data that the game put there, such as the identifier of your game account." },
        { name: "Reviews and images", text: "The score and text you write about a game, and the image you give it. Only you can see them. We keep the image as you send it, with any data it carries, such as the place where a photo was taken." },
        { name: "Messages you send us", text: "On the contact page: the subject, the text, your email, so we can answer, and, if it is about a save, the game, the version, the size and the reader. If you allow it, the save file goes too. We use them to fix the problem or consider the idea. They are not kept in the database of the site." },
        { name: "Technical records", text: "The server records the IP address and the page requested, to find failures and abuse. For now these records have no fixed time limit." },
      ],
    },
    {
      title: "Who else receives data",
      items: [
        { name: "IGDB", text: "When you search for a game, our server sends the title without saying who you are. Covers come straight from IGDB, which therefore sees your IP address." },
        { name: "Google Firebase and GitHub", text: "They only handle your sign-in if you choose to use Google or GitHub. These services may keep data outside the European Union." },
        { name: "Steam", text: "Only if you connect the account. You sign in on the Steam site, which belongs to Valve, in the United States. After that, our server asks it for your hours and achievements with your account identifier. Hours are asked for when you ask, when you add a game and twice a day. Achievements are asked for when you ask (except those of a game read or tried less than 10 minutes ago), when you add or choose a game, when its hours change and once a week. If a reading fails, we try again after an hour. The images of the achievements come straight from a server of Valve, which therefore sees the IP address of whoever opens the page." },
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
        "If you deactivate your account, you have 30 days to recover it. After that we delete your name, email, games, saves, reviews and images. Only a record without your name stays, with the date the account was created.",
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
