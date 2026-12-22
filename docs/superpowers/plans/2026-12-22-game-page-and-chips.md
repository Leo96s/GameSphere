# Ficha do jogo (PR A) e chips até God Gamer (PR B)

> Estado em 22/12/2026: aprovado pelo dono. PR A concluído; PR B concluído.

**Objetivo:** dois PRs seguidos para a `dev`. O PR B só começa com o PR A integrado.
**Fica de fora:** reviews públicas, recortar ou converter a imagem, esconder arquivados, mudar estados sozinho, leitor de Red Dead Redemption 2.

## PR A: ficha do jogo
- **Detalhes só de leitura:** nome, data, géneros e descrição passam a texto, e o servidor deixa de aceitar mudanças nesses campos.
- **Cor da caixa:** continua nos detalhes e guarda assim que a escolhes. O botão de remover o jogo mantém-se.
- **Estado no topo, ao lado de "Carregar save":** guarda ao escolher. Se falhar, volta ao anterior e avisa.
- **Estados:** Por jogar, A jogar, Em pausa, Terminado, 100% completo, Abandonado, Arquivado.
- **Review no fim dos detalhes:** nota inteira de 0 a 10, obrigatória, e texto opcional até 4000 letras. Podes mudá-la e apagá-la. Só tu a vês.
- **Imagem:** um jogo sem imagem, ou com imagem que não carrega, mostra um botão no cartão, na biblioteca e na ficha. Aceita JPG, PNG ou WebP até 5 MB. Na ficha, uma imagem tua pode ser trocada.

**Regras**
- "100% completo" conta também como terminado nas medalhas.
- Mudar o estado não tira horas, conquistas nem XP. Um arquivado continua na biblioteca, e o filtro de estado encontra-o.
- Os jogos importados da Steam continuam a entrar como "A jogar".
- A tua imagem ganha à do catálogo e conta para o teu 1 GB.
- Um nome errado só se corrige removendo o jogo e criando-o de novo, o que apaga os saves dele.

## PR B: conquistas gerais e medalhas em chips
- As quatro gerais passam a chips na página das medalhas, no formato das medalhas, com o XP já ganho e o total. As listas desaparecem.
- Níveis novos depois de Diamante: **Épico** roxo, **Lendário** dourado com brilho que passa, **Único** vermelho, **God Gamer** preto com contorno de cores.
- A partir de Épico o chip mantém seis pernas e troca os riscos por 1 a 4 estrelas, para o nível se perceber sem ver a cor.
- As gerais ficam fora da contagem das 75, dos filtros e das medalhas do perfil.

**Gerais, da primeira à última meta.** Nenhuma meta nem XP muda. Com duas metas no mesmo nível, o chip só muda na segunda, mas cada uma dá logo o seu XP.
- **Jogos jogados:** Bronze 5, Prata 10, Ouro 25, Platina 50, Diamante 100, Épico 200 e 300, Lendário 500 e 750, Único 1000 e 2000, God Gamer 5000 e 10 000.
- **Horas:** Bronze 50 e 100, Prata 250, Ouro 500, Platina 1000, Diamante 2500, Épico 5000 e 10 000, Lendário 20 000, Único 50 000, God Gamer 100 000.
- **Jogos a 100% e Jogos dedicados:** Bronze 1, Prata 3, Ouro 5, Épico 10, Lendário 25, Único 50, God Gamer 100. Não têm Platina nem Diamante.

**Medalhas: metas novas de Épico / Lendário / Único.** As metas até Diamante não mudam e as medalhas continuam sem dar XP.
- **Biblioteca:** jogos 500 / 1000 / 2000; terminados 250 / 500 / 1000; anos diferentes 40 / 45 / 50.
- **Horas:** total 20 000 / 50 000 / 100 000; num só jogo 7500 / 10 000 / 20 000; em jogos sem fim 10 000 / 20 000 / 50 000.
- **Jogos por horas:** com 10 h 400 / 750 / 1500; com 50 h 200 / 400 / 750; com 100 h 150 / 300 / 500.
- **Dedicação:** tempo de história 250 / 500 / 1000; tempo de completar 150 / 300 / 500.
- **Épocas:** antes de 2000 100 / 200 / 400; 2000 a 2009 120 / 250 / 500; 2010 a 2019 250 / 500 / 1000; desde 2020 300 / 600 / 1000.
- **Conquistas:** concluídas 5000 / 10 000 / 25 000; difíceis ou acima 1500 / 5000 / 10 000; épicas ou acima 400 / 1000 / 2500; cartão cheio 150 / 300 / 500; nível 150 / 200 / 300.
- **Saves lidos:** 120 / 250 / 500.
- **Géneros:** jogos 250 / 500 / 1000; horas 7500 / 15 000 / 30 000.
- **Estilos, ambientes, companhia e perspetiva:** escala comum 250 / 500 / 1000; escala rara 120 / 250 / 500; a solo 500 / 1000 / 2000.
- **Séries:** jogos da mesma série 16 / 20 / 25; séries com 2 ou mais jogos 50 / 80 / 120.
- **Estúdios:** diferentes 300 / 500 / 800; mesmo estúdio 30 / 40 / 50; países 30 / 35 / 40.
- **Aclamados:** nota 80 ou mais 300 / 500 / 800; nota 90 ou mais 75 / 100 / 150.

## Segurança e privacidade
- Só o dono lê ou muda a review e a imagem; para outra pessoa o jogo não existe (404).
- O tipo da imagem decide-se pelos primeiros bytes, nunca pelo nome. SVG e o resto são recusados. É servida com o tipo detetado e `nosniff`.
- Há limite de tamanho no nginx e no servidor, limite de pedidos por pessoa e quota verificada com o utilizador bloqueado.
- A imagem é apagada quando a trocas, removes o jogo ou apagas a conta.
- O servidor não converte a imagem: dados escondidos nela, como a localização de uma fotografia, ficam guardados e só tu os recebes. Tem de ser tratado antes dos perfis públicos.
- Sem dependências novas nem segredos. A política de privacidade passa a falar de reviews e imagens, em PT e EN.

## Como se faz
- **Padrão:** mantém-se a organização por funcionalidade.
- **PR A, servidor, `Features/Library`:** `LibraryController` e `LibraryService` ganham `PUT {id}/status`, `PUT {id}/color`, `PUT` e `DELETE {id}/review`, e perdem o `PUT {id}` que mudava tudo. Novos: `CoverController` e `CoverService` (receber, guardar e servir a imagem) e `CoverImage` (reconhecer o tipo pelos bytes).
- **PR A, outros no servidor:** `SaveFileService` e `AccountAnonymizer` contam e apagam a imagem; `MedalFacts` conta o 100% completo como terminado.
- **PR A, base de dados:** a migração `AddReviewsAndCovers` só acrescenta colunas opcionais, com a nota limitada a 0-10. Voltar atrás apaga reviews e a ligação às imagens.
- **PR A, site, `src/features/library`:** novos `StatusSelect`, `GameReview` e `CoverUpload`; mudam `DetailsTab`, `GamePage`, `LibraryPage` e `MemoryCard`. O botão da imagem fica fora da ligação do cartão, para funcionar com teclado. O `nginx` ganha um limite próprio.
- **PR B, servidor:** metas novas em `Medal.cs`; `GeneralAchievements` devolve cada grupo com valor, nível, XP e metas. Sem migração.
- **PR B, site, `src/features/medals`:** `medals.ts` (nove níveis), `MedalChip`, `MedalItem` e `MedalsPage`; cores em `style.css`.
- **Documentos:** critérios novos e "Alterações" na especificação, e `docs/security` no PR A.

## Critérios de aceitação
1. Nenhum pedido muda nome, data, géneros, descrição ou ligação ao catálogo de um jogo existente.
2. Estado e cor guardam sem botão, e uma falha repõe o anterior com aviso.
3. Os sete estados filtram a biblioteca e têm nome em PT e EN.
4. A review recusa notas fora de 0 a 10 ou com casas decimais, e textos com mais de 4000 letras.
5. A imagem respeita tipo, tamanho, quota e dono, e não deixa ficheiros para trás.
6. O botão da imagem só aparece sem imagem ou quando ela falhou, e funciona com teclado.
7. O XP e o nível de cada pessoa são iguais antes e depois do PR B, e nenhuma medalha desce.
8. Os níveis novos distinguem-se sem cor, com contraste de 4,5:1, e o brilho para com "reduzir movimento".

## Passos, em cada PR
1. Implementer: testes que falham e depois o código.
2. Tester, a partir deste plano; Reviewer e Verifier; uma única ronda de correções.
3. Validação: `dotnet test`, `npx vitest run`, `npm run build` e ponta a ponta em Docker.
4. Ensaio com uma cópia temporária dos teus dados, noutra porta e com o teu site ligado. Vejo os ecrãs em PT e EN, claro e escuro, a 1280 e 320 px.

**Paro e pergunto** antes de cada commit e PR, e se surgir um requisito novo ou uma falha depois da ronda de correções.
