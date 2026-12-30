# GameSphere

Biblioteca pessoal de jogos: guarda os teus saves e horas, lê o progresso a partir do save e transforma-o em conquistas, medalhas, XP e nível. Não vende, não descarrega nem executa jogos.

O que construir está em [docs/specs/game-library.md](docs/specs/game-library.md). A versão anterior, focada em quizzes, está arquivada em [GameSphere-Legacy](https://github.com/Leo96s/GameSphere-Legacy).

## Estado

| Área | Estado |
|---|---|
| Conta: registo, login, login social, recuperação de password e de conta | Disponível |
| Perfil: edição, mudança de email e password, desativação | Disponível |
| Biblioteca, saves, conquistas, medalhas e XP | Disponível |
| Aplicação de secretária, app móvel, perfis públicos e chat | Fases seguintes |

## Tecnologia

- `GameSphere_backend`: ASP.NET Core (.NET 10), Entity Framework Core e PostgreSQL 17.
- `GameSphere_backend.Tests`: testes de integração com PostgreSQL efémero (precisa de Docker).
- `GameSphere_frontend`: Vue 3, Vite e Tailwind.

## Testes

```bash
dotnet test GameSphere_backend.Tests/GameSphere_backend.Tests.csproj
cd GameSphere_frontend && npm ci && npm test && npm run build
```

## Configuração local segura

O backend não versiona credenciais. Copia `GameSphere_backend/appsettings.example.json` para
`GameSphere_backend/appsettings.json` apenas no teu ambiente local e substitui os valores de
exemplo por valores próprios. Não faças commit desse ficheiro.

Em ambientes de execução, usa variáveis de ambiente com a convenção do .NET:

```
ConnectionStrings__GameSphereDB
JwtSettings__SecretKey
JwtSettings__Issuer
JwtSettings__Audience
JwtSettings__ExpirationMinutes
InitialAdmin__Email
InitialAdmin__Password
EmailSettings__SmtpServer
EmailSettings__SmtpPort
EmailSettings__SenderEmail
EmailSettings__SenderName
EmailSettings__Username
EmailSettings__Password
EmailSettings__EnableSSL
```

`JwtSettings__SecretKey` deve ter pelo menos 32 bytes e todos os valores reais devem ser
mantidos apenas no gestor de segredos ou no ambiente de execução.

No Infisical, a pasta `/backend` do ambiente `dev` contém estas chaves já no formato .NET, como
referências aos segredos da raiz (por exemplo `${dev.JWT_SECRET}`), pelo que cada valor só se altera
num sítio. Para correr a API fora do Docker sem `appsettings.json` com credenciais:

```powershell
infisical run --env=dev --path=/backend -- dotnet run --project GameSphere_backend
```

A connection string desta pasta aponta para `localhost:5432`. O serviço `db` do Compose não publica
essa porta, por isso este modo requer um PostgreSQL acessível localmente nessa porta. Em Git Bash,
define `MSYS_NO_PATHCONV=1` para que `--path=/backend` não seja convertido num caminho do Windows.

`InitialAdmin__Email` e `InitialAdmin__Password` são obrigatórias para criar ou promover o
administrador inicial. Em Docker Compose, define `INITIAL_ADMIN_EMAIL` e
`INITIAL_ADMIN_PASSWORD` no Infisical (ou no ficheiro `.env` local) ou no ambiente de execução. A password não
é registada e deve ter pelo menos 8 caracteres.

O e-mail de cada utilizador é único. A migração cria o índice único sem alterar nem eliminar
dados: se uma base de dados legada já tiver e-mails duplicados, a migração falha e esses dados
devem ser resolvidos manualmente antes de voltar a aplicá-la.

## App para PC

A app (Windows e Linux, x64) procura os jogos instalados e junta-os à biblioteca. Precisa de um site a
correr, por omissão em `http://localhost:8080`.

### Instalar

As versões da app estão nos [Releases](https://github.com/Leo96s/GameSphere/releases) com a etiqueta
`desktop-v<versão>`. Não é preciso o .NET nem permissões de administrador.

- **Windows:** descarrega e abre o ficheiro `…Setup.exe`. A app não está assinada, por isso o Windows
  avisa de "editor desconhecido": confirma que o ficheiro veio desta página antes de escolheres
  "Mais informações" e "Executar mesmo assim". Desinstalar não apaga os dados da app.
- **Linux:** descarrega o ficheiro `.AppImage`, guarda-o numa pasta onde possas escrever (para a app se
  poder atualizar), dá-lhe permissão de execução (`chmod +x`) e abre-o. Precisa do FUSE 2
  (`fuse2` ou `libfuse2`).

A app procura uma versão nova sempre que abre e só se atualiza quando carregas em "Atualizar". Em
Definições podes ligar "Abrir com o sistema".

Na bandeja, a app vê que jogos estão abertos e, ao fechar um, envia o tempo jogado e o save: sozinha
quando não há dúvida sobre qual é, senão pergunta uma vez. No fim avisa das conquistas ganhas (os avisos
desligam-se em Definições).

### A partir do código

Precisa do .NET SDK 10. Uma cópia compilada assim não procura versões novas nem se atualiza:

```powershell
dotnet run --project GameSphere_desktop
dotnet test GameSphere_desktop.Tests
```

Para experimentar sem mexer na instalação de sempre, usa outra pasta de dados:
`dotnet run --project GameSphere_desktop -- --data <pasta>`.

### Publicar uma versão

Muda `<Version>` em `GameSphere_desktop/GameSphere_desktop.csproj` e as notas em
`GameSphere_desktop/CHANGES.txt` (até 3 linhas de texto simples em `[pt]` e em `[en]`). Depois corre o
workflow **Desktop packages** na `main` com `publish` ligado: na `dev` só cria e prova os pacotes.

## Ambiente Docker

### Pré-requisitos

Instala o Docker Desktop, que inclui o Docker Compose, e confirma que o daemon do Docker está em execução.

Os segredos locais vivem no [Infisical](https://eu.infisical.com) (região EU), no ambiente `dev` do projeto GameSphere, com os mesmos nomes de `.env.example`. O repositório versiona apenas `.infisical.json`, que identifica o projeto e não contém segredos. Em cada máquina nova, instala o CLI e autentica-te uma vez:

```powershell
winget install infisical
infisical login
```

Os comandos Docker Compose abaixo são executados através de `infisical run`, que injeta os segredos como variáveis de ambiente no processo do Compose. Os ficheiros Compose não precisam de alterações porque já leem tudo do ambiente.

Como alternativa offline, podes continuar a usar um `.env` local criado a partir do exemplo (substitui todos os valores `CHANGE_ME`) e omitir o prefixo `infisical run --env=dev --`. `DATABASE_CONNECTION_STRING` deve ser uma connection string Npgsql completa para o serviço `db`; em produção, fornece-a já formatada pelo gestor de segredos ou CI.

```powershell
Copy-Item .env.example .env
```

O ficheiro `.env` é exclusivamente local: não o faças commit nem o copies para um servidor. Em produção, fornece as variáveis através de um gestor de segredos, CI ou de `--env-file` apontado para um ficheiro fora do repositório.

### Desenvolvimento

O frontend de desenvolvimento corre em HTTPS, porque o login social do Firebase exige que o handler `/__/auth/*` seja servido no mesmo domínio da app. Instala o [mkcert](https://github.com/FiloSottile/mkcert) e gera o certificado local uma vez por máquina (a pasta `certs/` está no `.gitignore`):

```powershell
mkcert -install
mkdir certs
mkcert -cert-file certs/localhost.pem -key-file certs/localhost-key.pem localhost 127.0.0.1 ::1
```

Sem a pasta `certs/` o `docker compose up` falha de propósito (o bind mount não a cria), em vez de o Vite correr em HTTP sem proxies.

Inicia o PostgreSQL, aplica as migrações e arranca a API e o frontend com hot reload:

```powershell
infisical run --env=dev -- docker compose -f compose.yml -f compose.dev.yml up --build
```

URLs locais:

- Frontend: <https://localhost:5173>
- API: <https://localhost:5173/api> (via proxy do Vite) ou diretamente em <http://localhost:5095>
- Swagger: <http://localhost:5095/swagger>

Para parar os serviços, preservando o volume do PostgreSQL:

```powershell
infisical run --env=dev -- docker compose -f compose.yml -f compose.dev.yml down
```

Se precisares de executar as migrações EF Core novamente depois de uma alteração:

```powershell
infisical run --env=dev -- docker compose -f compose.yml -f compose.dev.yml run --rm migrate
```

### Login social (Firebase)

O popup do Google e do GitHub usa o handler do Firebase (`/__/auth/handler`). Se o handler estiver em `gamesphere-9f7dc.firebaseapp.com`, browsers que bloqueiam armazenamento de terceiros (Vivaldi, Brave, Safari) deixam o popup em branco. Por isso, em dev o `authDomain` é `localhost:5173` (`VITE_FIREBASE_AUTH_DOMAIN`) e o Vite faz proxy de `/__/auth` e `/__/firebase` para o domínio Firebase do projeto. O Nginx de produção tem as mesmas locations para um futuro domínio próprio.

Configurações externas necessárias (uma vez):

1. Google Cloud Console, cliente OAuth Web do Firebase: URI de redirecionamento autorizado `https://localhost:5173/__/auth/handler` e origem JavaScript `https://localhost:5173`.
2. GitHub, OAuth App ligada ao Firebase: Authorization callback URL `https://localhost:5173/__/auth/handler`. Até haver domínio de produção, o GitHub fica a funcionar só em dev.
3. Firebase Console, Authentication, Authorized domains: confirma que `localhost` está na lista (vem por omissão).

### Validação local das imagens de produção

Constrói e arranca localmente as imagens de produção com o Nginx como ponto de entrada. Este fluxo usa HTTP apenas em `localhost` e não substitui um deployment público com terminação TLS:

```powershell
infisical run --env=dev -- docker compose -f compose.yml -f compose.prod.yml up --build -d
```

O CORS da API de producao aceita a origem definida por `CORS_ALLOWED_ORIGIN`; o Compose usa `http://localhost:8080` por defeito. Num deployment publico, substitui-o pela origem HTTPS real do frontend.

O cabecalho `Host` aceite pela API e definido por `API_ALLOWED_HOST`; o Compose usa `localhost` por defeito. Num deployment publico, substitui-o pelo dominio real da API (apenas o nome do host, sem porta). Fora de Development, a API falha ao arrancar se `AllowedHosts` ficar por definir ou como `*`.

Com os contentores em segundo plano (`-d`), a API e o site voltam a arrancar sozinhos com o computador, até serem parados. Em Linux, o serviço do Docker tem de estar ligado no arranque (`sudo systemctl enable docker.service`).

A aplicação fica disponível em <http://localhost:8080>. A API não é publicada diretamente; é acessível internamente através do caminho `/api`.

Para parar os serviços, preservando o volume do PostgreSQL:

```powershell
infisical run --env=dev -- docker compose -f compose.yml -f compose.prod.yml down
```

Os comandos `down` não usam `--volumes`, para que os dados locais do PostgreSQL não sejam removidos.
