# Leitor automático, PR 2B: saves do Unreal (GVAS)

> Estado em 23/12/2026: concluído.

**Objetivo:** o leitor automático abrir os saves normais do Unreal Engine 4 e 5 (até à 5.3) com as mesmas regras dos outros formatos.
**Fica de fora:** o formato de etiquetas da 5.4 em diante, saves cifrados ou com compressão própria do jogo, XOR à volta de GVAS, e leitores para um jogo só.

Continuam a valer `2026-12-22-automatic-save-reader.md` e `2026-12-23-automatic-reader-real-saves.md`, incluindo as precisões.

## Regras

### 1. Abordagem
`UnrealFormat` (novo, `ISaveFormat`) traduz o GVAS para JSON estrito e entrega-o ao código comum (`JsonNumbers`), como o `LooseJsonFormat` faz. Assim nomes, listas, níveis, recusas e coleções seguem exatamente as mesmas regras, sem as repetir. Fica dentro das camadas conhecidas (gzip, zlib, Base64), mas não entra na procura de XOR. É tentado pela assinatura, por isso não custa nada aos outros formatos.

### 2. Cabeçalho (little-endian)
- `GVAS`, versão do save (int32: 2 ou 3), versão do pacote UE4 (int32, 503 a 522), versão do pacote UE5 (int32, só na versão 3 do save), versão do motor (3 × uint16, uint32 e texto), formato das versões próprias (int32, só 3), quantidade (int32) e 20 bytes por cada uma, nome da classe (texto).
- Versão do pacote UE5 a partir de 1012 (Unreal 5.4) ou qualquer outro valor fora destes: não é lido, fica "Leitor em falta".
- Texto: int32 com o comprimento, incluindo o zero final; negativo é UTF-16; zero é vazio. O zero final é obrigatório.

### 3. Propriedades
- Cada uma: nome, tipo, tamanho (int32), índice (int32), dados do tipo, 1 byte que diz se há identificador (mais 16 bytes) e o conteúdo com o tamanho indicado. `None` termina a lista. Dados do tipo: Struct tem nome e 16 bytes; Bool tem 1 byte com o valor; Byte, Enum, Array e Set têm um nome; Map tem dois.
- **Números:** Int8, Int16, Int, Int64, UInt16, UInt32, UInt64, Float, Double, e Byte sem enumeração. `NaN` e infinito passam a `null`. **Bool** é booleano. **Str, Name e Enum** são textos; de `EKind::Boss` fica `Boss`.
- **Struct:** um objeto, se o conteúdo for uma lista de propriedades que acaba exatamente no tamanho indicado. Se não for (Vector, DateTime, Guid e outras em binário), é saltada pelo tamanho e nada do que lá se leu fica.
- **Array e Set:** de valores simples, uma lista, mas só quando o nome é o de uma coleção do dicionário; nos outros casos é saltada, para uma imagem guardada em bytes não gastar os limites. Um Array de Struct tem uma etiqueta interior e é uma lista de objetos. O Set e o Map têm um int32 de removidos antes da quantidade; se não for zero, são saltados.
- **Map:** com chave de texto (Str, Name, Enum) ou número, um objeto com essas chaves; valores simples ou Struct. Qualquer outro é saltado.
- Qualquer outro tipo é saltado pelo tamanho. Um elemento de lista ou mapa que não acabe no tamanho indicado faz saltar essa propriedade inteira.
- **Nomes de Blueprint:** o sufixo `_<número>_<32 hexadecimais>` é retirado (`Kills_10_3740…` é `Kills`).
- Um erro nas propriedades da raiz (tamanho negativo ou além do fim, texto inválido, falta de `None`) recusa o ficheiro por inteiro. Os bytes depois do último `None` são ignorados.

### 4. Dicionário
- Coleção nova `auto:set:people`: `npcs`, `npc` ou `people`, com `visited`, `met`, `found` ou `discovered`.
- `seen` e `read` passam a ser ações válidas só para documentos (`SeenDocuments`). Com qualquer outra coisa continuam desconhecidas, porque costumam ser avisos já vistos no menu.
- `cached` passa a recusar tudo o que está por baixo: são dados guardados de outras pessoas (`CachedPlayerInfo`).
- Textos PT e EN para a chave nova; o texto dos documentos tem de servir para vistos, lidos e encontrados.

### 5. Segurança
- Todos os tamanhos, comprimentos e quantidades são verificados contra o que resta do bloco atual antes de serem usados ou de se reservar memória. Uma quantidade nunca reserva memória.
- Mantêm-se 64 níveis, 200 000 valores, 32 MB e 1,5 s, com o prazo verificado também a saltar propriedades e elementos. O JSON produzido conta para os 32 MB.
- Nada é desserializado para tipos, nenhum nome de classe do ficheiro é usado, e nenhum texto sai do leitor ou vai para registos.

### 6. Releitura
`SaveReaderCatalog.Revision` passa a 7. Os conjuntos guardados só ganham conquistas.

## Precisões (23/12/2026, depois da revisão)

Prevalecem sobre o texto acima. Uma medida errada é pior do que uma em falta.

1. **Arrays estáticos:** um nome (o original, com sufixo) que apareça no mesmo bloco com índice diferente de 0 não dá nenhuma medida, nem o elemento 0 nem o que está dentro das structs. Se só o elemento 0 foi gravado, não se distingue de um valor normal; é uma limitação aceite.
2. **Listas de bytes:** um Array ou Set de Byte numérico é sempre saltado, também com nome de coleção. Os bytes de enumeração, gravados como nomes, contam. Uma lista vazia continua a valer 0.
3. **`seen` e `read`** têm o grau das formas novas (precisão 2 do PR 2A), para nunca anularem `foundNotes` ou `discoveredBooks`.
4. **Posições vazias:** num Array ou Set de Name, o texto `None` não é escrito, porque é assim que o Unreal grava um nome vazio. `EWeapon::None` conta, porque é um valor de cada jogo.
5. **Textos UTF-16:** os que são ignorados (cabeçalho, nomes interiores) são só validados, sem cópia nem conversão. Nos outros, o tamanho é verificado contra o que resta dos 32 MB antes de converter, sem o somar duas vezes. Um nome de propriedade maior do que o limite do dicionário não precisa de ser convertido.
6. **Versão UE5:** aceita-se de 1000 a 1010. A 1011 já acrescenta dados à etiqueta e nenhuma versão pública a usa.
7. **`::`** só é cortado em enumerações e em chaves de mapa do tipo Enum, nunca em Str ou Name.
8. **Testes dos saves pesados:** verificam também o resultado, e não só o tempo.

## Critérios de aceitação
1. O mesmo save inventado dá as mesmas medidas em JSON e em GVAS: totais, nível, marcas, coleções, pares `name`/`value`, qualificadores num mapa e níveis de cima.
2. Lê as versões 2 (UE4) e 3 (UE5 até 5.3) do save, dentro de gzip, zlib e Base64; a 5.4 em diante fica sem leitor.
3. Structs binárias, tipos desconhecidos e listas de bytes não impedem a leitura do resto.
4. Dados de outras pessoas em cache, avisos do menu e níveis dentro de listas não dão medidas.
5. Ficheiros cortados em qualquer posição, com bytes alterados, com tamanhos ou quantidades absurdos, ou muito fundos não dão erro e terminam em menos de 2 segundos, sem reservar memória fora do limite.
6. Os outros formatos, os leitores próprios, as horas, a Steam e as conquistas ganhas não mudam.
7. Uma segunda pessoa vê o mesmo conjunto sem save, com nomes em PT e EN.
8. Em cópias dos saves do dono, o OPP e o Chained Together abrem.

## Ficheiros
`Features/Saves/Readers/Automatic/`: `UnrealFormat.cs` (novo; separar a leitura binária segura noutro ficheiro se ajudar), `AutomaticReader`, `CounterVocabulary`, `RecordVocabulary`, e `JsonNumbers` só se for preciso para o reutilizar. `SaveReaderCatalog`, `pt.js`, `en.js`, `docs/specs/game-library.md` (critérios no fim e "Alterações") e `docs/security/save-upload.md`. Sem dependências novas nem migração. Os testes constroem os GVAS em memória com um pequeno escritor de teste; nenhum ficheiro real entra no repositório.

## Validação
`dotnet test GameSphere_backend.Tests`; em `GameSphere_frontend`, `npx vitest run` e `npm run build`; `git diff --check`; ensaio com E2E numa cópia da base de dados; cópias dos saves do dono lidas só neste PC.

## Paragem
Requisito novo, falha depois da única ronda de correções, ou antes do commit e do PR.
