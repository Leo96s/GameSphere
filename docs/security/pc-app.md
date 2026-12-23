# Modelação de ameaças: app para PC

- Data: 23/12/2026
- Especificação: [Biblioteca de jogos e conquistas](../specs/game-library.md), critérios 88 a 97
- Estado: aprovada com o plano, para o servidor e o site. Os riscos da própria app são revistos antes do PR 2.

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

Atrás do Nginx, os limites por endereço são partilhados por todas as pessoas, como já acontece nas rotas da conta. A resolver antes de abrir o site.

## Privacidade

| Dado pessoal | Finalidade | Fundamento | Quem acede | Retenção | Sai para terceiros? |
|---|---|---|---|---|---|
| Nome e sistema do PC, último uso | Reconhecer e desligar PCs | Contrato | Só o dono | Até desligar, 90 dias sem uso, ou o fim da conta | Não |
| Títulos, números da Steam e horas guardadas no PC dos jogos instalados | Juntá-los à biblioteca | Contrato, a pedido da pessoa | Só o dono; os que não são juntos não ficam guardados | Com o jogo | Título e número da Steam ao IGDB, sem identificar a pessoa |
| Início e duração de cada sessão | Contar horas sem repetir | Contrato | Só o servidor | Com o jogo | Não |

DPIA necessária: não, pelas razões da [análise do envio de saves](save-upload.md).

## Revisão

- [x] Todas as fronteiras de confiança percorridas.
- [x] Riscos altos com mitigação verificável.
- [x] Dados pessoais com finalidade, fundamento e retenção.
- [x] Verificações executadas em 23/12/2026: suites do servidor e do site, ponta a ponta e ensaio com uma cópia da base de dados.
