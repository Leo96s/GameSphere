# Modelação de ameaças: zona de contacto

- Data: 23/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 69 a 77
- Estado: aprovado

## O que estamos a construir

Uma pessoa com conta escreve ao dono do site sobre um save que não funciona, um erro ou uma sugestão. O servidor envia um email com a mensagem e, se a pessoa autorizar, com o save comprimido. Nada fica na base de dados.

```mermaid
flowchart LR
  user[Browser] -->|1. mensagem, com cookie de sessão| api[API]
  api -->|2. jogo e save da própria pessoa| db[(PostgreSQL)]
  api -->|3. só com autorização| files[(Volume de saves)]
  api -->|4. email| smtp[Serviço de email]
  smtp --> inbox[Email do projeto]
```

Fronteiras de confiança: browser e servidor; servidor e serviço de email; um utilizador e outro; o ficheiro enviado e quem o abre no email.

Activos: saves, endereço de email das pessoas, endereço que recebe as mensagens, caixa de correio do projeto, reputação da conta de envio.

## Ameaças

| ID | Fluxo ou componente | STRIDE | Ameaça | Probabilidade | Impacto | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|---|---|
| C1 | API | I | Alguém recebe o save de outra pessoa indicando o identificador dele | Média | Alto | Mitigar | Jogo e save procurados pelo utilizador da sessão; dados alheios respondem 404; o destino é fixo no servidor | Testes com duas pessoas |
| C2 | Email | T | Mudanças de linha no título ou no nome do ficheiro acrescentam cabeçalhos | Média | Alto | Mitigar | Assunto e nome do anexo sem caracteres de controlo; o destino e a resposta vêm da configuração e da conta, não do pedido | Teste com título e nome hostis |
| C3 | Email | T | HTML na mensagem engana quem lê | Média | Médio | Mitigar | Todo o texto passa por `HtmlEncoder` | Teste com HTML |
| C4 | API | D, S | Muitas mensagens enchem a caixa de correio ou gastam a quota da conta de envio | Média | Médio | Mitigar | Só com conta ativa; 3 por minuto e 10 em 24 horas por conta, também quando o envio falha. O limite de 24 horas está em memória e recomeça com o servidor | Testes de 429 |
| C5 | Anexo | D | Um save enorme esgota a memória ou é recusado pelo serviço de email | Média | Médio | Mitigar | Saves até 50 MB; a compressão para assim que passa 15 MB e nada é enviado; o limite de 24 horas é consultado antes de comprimir; no máximo dois envios com anexo ao mesmo tempo, com 5 s de espera e depois 503; o anexo não é copiado para um segundo buffer | Testes com um save que não comprime, com o limite esgotado e com três envios em simultâneo |
| C6 | Envio | D | O serviço de email deixa pedidos pendurados | Média | Médio | Mitigar | Prazo próprio de 50 s; a falha responde 503, com um código diferente quando a mensagem pode já ter seguido, para a pessoa não a repetir sem saber | Testes com um servidor que não responde, que recusa e que corta a ligação |
| C7 | Email do projeto | E | O save anexado é um ficheiro malicioso aberto pelo dono | Baixa | Alto | Aceitar | Vai comprimido e só é lido como dados; o dono não o deve executar. Executáveis e ficheiros comprimidos já são recusados no envio do save | Testes do envio de saves |
| C8 | Registos | I | Mensagem, endereço ou nome do ficheiro ficam nos registos | Média | Médio | Mitigar | O envio regista só o tipo do erro e o código de estado SMTP; fechar a página não é registado como erro; um save em falta regista só o número | Testes dos registos |
| C9 | Site | I | O endereço que recebe as mensagens fica visível | Baixa | Baixo | Mitigar | Só existe na configuração do servidor e nunca é devolvido | Revisão do contrato da API |

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? | Logs/analytics? | Exportar/apagar |
|---|---|---|---|---|---|---|---|
| Email da pessoa | Responder | Contrato, a pedido da pessoa | O dono do site | Até a mensagem ser tratada | Serviço de email | Não | A pedido, apagado da caixa de correio |
| Texto da mensagem | Corrigir o erro ou avaliar a ideia | Contrato | O dono | Igual | Serviço de email | Não | Igual |
| Save anexado (pode ter o identificador da conta de jogo) | Aprender a ler o formato | Consentimento, pedido em cada mensagem e desligado por omissão | O dono | Apagado pelo dono quando o leitor estiver feito | Serviço de email | Não | A pedido |

A base de dados não guarda as mensagens. Apagar a conta não apaga os emails já recebidos nem o save que lhes foi junto; a política de privacidade diz que se pode pedir para os apagar.

DPIA necessária: não, pelas razões da [análise do envio de saves](save-upload.md).

## Limites conhecidos

- O limite de 24 horas recomeça quando o servidor reinicia.
- Depois do prazo, o serviço de email pode ainda entregar a mensagem, e a pessoa pode enviá-la outra vez.

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
