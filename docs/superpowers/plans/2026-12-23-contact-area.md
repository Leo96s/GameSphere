# Zona de contacto

> Estado em 23/12/2026: concluído. Um PR para a `dev`.

**Objetivo:** uma pessoa com conta avisa o dono de um save que não funciona (ou de um erro ou sugestão) e ele recebe um email, com o save em anexo se a pessoa autorizar.
**Fica de fora:** ecrãs do `.exe` e da app móvel (usarão o mesmo endpoint), conversa dentro do site, área de administração, mensagens de quem não tem conta.

## Comportamento
- Página `/contact`, só com sessão iniciada, com ligação no rodapé. Campos: assunto (save que não funciona, erro, sugestão), jogo da biblioteca (obrigatório no primeiro assunto), versão do save e mensagem (10 a 2000 caracteres).
- Nos saves com "Leitor em falta", botão "Avisar que não funciona", que abre a página já preenchida.
- Pergunta "Autorizas juntar este save à mensagem, para testes?", desligada por omissão, com o nome e o tamanho do ficheiro e para que serve.
- O save vai comprimido em gzip. Se passar de 15 MB depois disso, a página diz que é grande demais e a mensagem segue sem ele, só depois de a pessoa confirmar.
- Se o envio falhar, a página diz que não foi enviada e mantém o texto. Nada fica guardado na base de dados.
- PT e EN; estados a enviar, enviado, erro e limite atingido.

## Servidor
- `Features/Contact/`: `ContactController` (`POST /api/contact`), `ContactService`, `ContactRequest`, `ContactOptions`. `IEmailService` ganha um método com anexo e `Reply-To`; o atual não muda.
- Destino em `CONTACT_EMAIL`; sem valor, usa o email de envio do projeto. Nunca é devolvido ao site.
- O email leva assunto, jogo, versão, leitor e tamanho do save, mensagem e endereço da pessoa em `Reply-To`.

## Segurança e privacidade
- Só se anexa um save da própria pessoa, procurado pelo id dela; um id de outra pessoa responde 404.
- Texto escapado no HTML; título e nome de ficheiro sem mudanças de linha nos cabeçalhos do email.
- Limites: 3 por minuto e 10 por dia, por conta.
- Registos sem mensagem, endereço nem nome de ficheiro.
- Atualizar a política de privacidade (PT e EN), a especificação e o modelo de ameaças. O dono apaga o anexo quando o leitor estiver feito.
- Sem dependências novas e sem migração.

## Critérios de aceitação
1. Uma mensagem válida gera um email para o destino certo, com `Reply-To` da pessoa.
2. Sem autorização, o save nunca é anexado. Com ela, o anexo descomprimido é igual ao original.
3. Um save de outra pessoa, ou que não existe, responde 404 e não envia nada.
4. HTML e mudanças de linha na mensagem, no título e no nome do ficheiro não alteram o email.
5. Um save acima do limite não é enviado e a pessoa é avisada antes.
6. Se o email falhar, a resposta é de erro e o texto fica na página.
7. O limite por minuto e por dia responde 429 com uma mensagem clara.
8. O botão só aparece nos saves sem leitor e preenche jogo e versão.
9. Tudo em PT e EN, em 320 px, com teclado e leitor de ecrã.

## Validação
`dotnet test GameSphere_backend.Tests`; `npx vitest run`; `npm run build`; E2E numa cópia; no fim, uma mensagem real de teste enviada pelo dono.

## Paragem
Requisito novo, falha depois da ronda de correções, ou antes do commit e do PR.

## Contrato técnico
- **Pedido** `POST /api/contact`, JSON: `subject` (`save`, `bug`, `suggestion`), `gameId?`, `saveId?`, `message`, `includeSave`. Com `save`, `gameId` é obrigatório e `saveId` opcional. `includeSave` sem `saveId` responde 400. Nos outros assuntos, `gameId`, `saveId` e `includeSave` são recusados com 400. Mensagem: 10 a 2000 caracteres depois de tirar espaços das pontas. Resposta 204.
- **Conta:** política `ActiveUserRequirement`, herda de `FeatureController`, erros com `code`.
- **Erros:** 404 `game_not_found`/`save_not_found` (reutilizar os códigos que já existam), 413 `contact_save_too_large`, 429 do limite por minuto, 429 `contact_daily_limit`, 503 `contact_unavailable` quando o email falha.
- **Anexo:** lido do armazenamento pela chave do save da própria pessoa, comprimido para memória, parando logo que passe de 15 MB. Nome: o do save, limpo de caracteres de controlo, mais `.gz`. Tipo `application/gzip`.
- **Save grande demais:** só o servidor sabe o tamanho comprimido. A página mostra o aviso ao receber o 413 e oferece "Enviar sem o save", mantendo o texto. Nada é enviado antes dessa escolha.
- **Email:** `IEmailService` ganha um segundo método que recebe uma mensagem (destino, assunto, HTML, `ReplyTo`, anexo opcional) e um `CancellationToken`. O `SmtpClient.Timeout` não vale para envios assíncronos: usar um prazo próprio de 50 s. O texto da pessoa passa por `HtmlEncoder`, com as mudanças de linha visíveis. O assunto do email não tem caracteres de controlo.
- **Limites:** `AddUserRateLimit` com 3 por minuto; limite diário de 10 por conta em memória, contado depois de validar e antes de enviar (reinicia com o servidor, o que é aceite).
- **Destino:** `ContactOptions.Recipient`, de `CONTACT_EMAIL` (`Contact__Recipient: ${CONTACT_EMAIL:-}` nos dois ficheiros do Compose e em `.env.example`), validado no arranque se estiver preenchido; vazio usa `EmailSettings.SenderEmail`.
- **Site:** `src/features/contact/ContactPage.vue`, `src/services/contactService.js`, rota `/contact` com sessão obrigatória, ligação no rodapé só com sessão iniciada, `/contact?game=ID&save=ID` preenche o formulário. Reutilizar componentes de `components/ui`, `errorMessage` e os textos de `errors.*`. Prazo do pedido: 60 s. Botão em `SavesTab.vue` só quando `save.reader` é nulo. Confirmar que o Nginx não corta antes dos 60 s; se cortar, ajustar só esta rota.
- **Documentos:** critérios novos no fim da especificação e entrada em "Alterações"; `docs/security/contact.md` no formato dos outros; `policy.ts` em PT e EN (o que é enviado, a quem, para quê e durante quanto tempo, incluindo que a mensagem fica no email do projeto até ser tratada), com `UPDATED_AT` de 2026-12-23.

## Arranque com o PC
- `restart: unless-stopped` em `api-prod` e `frontend-prod` no `compose.prod.yml`. O `migrate` continua sem reinício.
- Uma linha no README: em Linux, o serviço do Docker tem de estar ligado no arranque (`sudo systemctl enable docker.service`).

## Precisões depois da revisão (23/12/2026)
1. **Envio incerto.** "A mensagem não foi enviada" só aparece quando é certo (400, 404, 413, 429 ou recusa do serviço de email). Sem resposta HTTP, com 502/504 ou com o prazo de 50 s esgotado (503 com o código novo `contact_unconfirmed`), a página diz que não foi possível confirmar o envio e que a mensagem pode já ter seguido. O texto mantém-se sempre.
2. **Privacidade.** A política diz, em PT e EN, que apagar a conta não apaga as mensagens de contacto já recebidas nem o save que lhes foi junto, e que se pode pedir para as apagar.
3. **Memória.** O limite diário é consultado antes de comprimir e só é gasto depois. No máximo dois envios com anexo ao mesmo tempo em todo o servidor; quem não tiver lugar em 5 s recebe 503 `contact_busy`, sem gastar o limite diário. O anexo não é copiado para um segundo buffer.
4. **Versão pedida.** "Tentar de novo" mantém a versão pedida enquanto o jogo for o mesmo.
5. **Saves a carregar.** A página mostra que está a carregar as versões e, no assunto "save", o envio espera pelo fim ou pela falha dessa leitura.
6. **Assunto.** O preenchimento automático não muda um assunto que a pessoa já escolheu.
7. **Limite diário.** Os textos falam em 24 horas. Um envio falhado continua a contar.
8. **Registos.** Junta-se o `StatusCode` do SMTP; a pessoa fechar a página não é registado como erro.
9. **README.** O comando de produção usa `up --build -d` e diz que o arranque automático depende disso.
