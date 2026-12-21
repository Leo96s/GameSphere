# Modelação de ameaças: horas da Steam

- Data: 21/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 8 e 9
- Estado: por aprovar

## O que estamos a construir

A pessoa liga a sua conta Steam e o servidor lê de lá as horas dos jogos que ela tem na biblioteca.

```mermaid
flowchart LR
  user[Browser] -->|1. pede a ligação| api[API]
  user -->|2. entra com a palavra-passe| login[Site da Steam]
  login -->|3. devolve uma resposta assinada| user
  user -->|4. entrega a resposta| api
  api -->|5. confirma a resposta| login
  api -->|6. lê os jogos, com a chave no cabeçalho| steam[API da Steam]
  api --> db[(PostgreSQL)]
```

Fronteiras de confiança: browser e servidor; servidor e Steam; um utilizador e outro.

Activos: chave da API da Steam, identificador Steam de cada pessoa, horas de jogo.

## Ameaças

| ID | Fluxo ou componente | STRIDE | Ameaça | Probabilidade | Impacto | Resposta | Mitigação | Verificação |
|---|---|---|---|---|---|---|---|---|
| S1 | Ligação | S | Alguém diz ser dono de uma conta Steam que não é sua | Alta | Médio | Mitigar | O identificador nunca é escrito à mão; vem numa resposta que a Steam confirma ao servidor | Testes com resposta alterada e com recusa da Steam |
| S2 | Ligação | S, T | Alguém faz outra pessoa ligar a conta Steam errada, com um endereço preparado | Média | Médio | Mitigar | O pedido leva um código cifrado com o utilizador, válido 15 minutos | Teste com a resposta de outro utilizador |
| S3 | Ligação | S | Uma resposta de outro site ou já usada é aceite | Média | Médio | Mitigar | Endereço da Steam fixo no código; campos assinados obrigatórios; a Steam só confirma cada resposta uma vez | Testes por campo. O uso único depende da Steam |
| S4 | API da Steam | I | A chave fica visível | Média | Alto | Mitigar | Chave só em variável de ambiente, enviada num cabeçalho e não no endereço; destino fixo, sem redirecionamentos; sem registo destes pedidos | Teste do cabeçalho e do endereço |
| S5 | Endereço de regresso | I | O identificador Steam fica nos registos ou no histórico do browser | Alta | Médio | Mitigar | O Nginx não regista esta página nem deixa o endereço seguir para outros pedidos; a página limpa-o antes de o usar | Teste E2E do cabeçalho; verificação dos registos em 21/12/2026 |
| S6 | API | I, T | Ver ou mudar as horas de outra pessoa | Alta | Alto | Mitigar | Todas as consultas filtram pelo utilizador da sessão; jogos alheios respondem 404 | Testes com dois utilizadores |
| S7 | API da Steam | D | A Steam falha, demora ou devolve dados enormes | Média | Médio | Mitigar | 8 s de limite, 16 MB por resposta, 20 pedidos por minuto e por conta; até 100 jogos por importação, e só os que a conta tem; as horas antigas ficam | Testes de falha, de perfil privado e de limites da importação |

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? | Logs/analytics? | Exportar/apagar |
|---|---|---|---|---|---|---|---|
| Identificador Steam | Ler as horas | Contrato, a pedido da pessoa | Só o servidor; não é mostrado nem devolvido pela API | Até desligar, ou 30 dias após desativar a conta | Só para a Steam | Não | Apagado ao desligar |
| Horas da Steam | Mostrar o tempo jogado | Contrato | Só o dono | Igual | Não | Não | Apagadas ao desligar |

Atualizar ou desligar a Steam pode dar ou retirar conquistas de horas, e o respetivo XP, porque as horas que contam mudam.

A lista completa de jogos é lida, mas só se guardam os que estão na biblioteca. As horas são lidas quando a pessoa pede, quando junta um jogo e cerca de duas vezes por dia, o que é dito antes de ligar.

DPIA necessária: não, pelas razões da [análise do envio de saves](save-upload.md).

## Limites conhecidos

- A Steam só mostra jogos de perfis com "Detalhes dos jogos" público.
- O formato da resposta não está na documentação oficial. Foi confirmado em 21/12/2026 com uma chave e uma conta reais; um perfil que não mostra os jogos devolve uma resposta vazia.
- Os jogos de fora da Steam que a pessoa juntou à aplicação não vêm na API. Ficam para o `.exe` da fase 2.

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
