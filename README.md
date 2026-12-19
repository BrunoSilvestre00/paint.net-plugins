# Paint.NET Plugins

Plugins de efeito para o [Paint.NET](https://www.getpaint.net/) 5.x (.NET 11).

## Plugins

| Plugin | Nome em inglês | Menu | O que faz |
|---|---|---|---|
| **Erosão de Contorno** | **Contour Erosion** | Efeitos → Objeto (*Effects → Object*) | Recua o contorno de uma forma N pixels para dentro (erosão morfológica do canal alfa), com borda seca ou com blur. |
| **Inclinação** | **Skew** | Efeitos → Distorção (*Effects → Distort*) | Inclina (cisalhamento/skew) o conteúdo da seleção com uma roleta de ângulo, na horizontal ou na vertical. |
| **Rotação** | **Rotate** | Efeitos → Distorção (*Effects → Distort*) | Rotaciona o conteúdo da seleção com uma roleta de ângulo, em torno do centro do objeto ou da seleção. |
| **Curvar** | **Curve** | Efeitos → Distorção (*Effects → Distort*) | Curva o objeto em arco de círculo (bom para texto): a largura passa a ocupar um arco de N graus e cada letra gira junto, sem esticar. |
| **ShapeFit** | **ShapeFit** | Efeitos → Distorção (*Effects → Distort*) | "Liquify automático": deforma o objeto da camada para preencher a forma da seleção. Sem janela, aplica direto. |
| **Contorno Interno** | **Inline Object** | Efeitos → Objeto (*Effects → Object*) | Desenha uma borda **interna** na área selecionada (o contrário do Outline Object), com cor, espessura, antialias e blur; a cor padrão é a primária do Paint.NET. Prévia em tempo real. |
| **Grade de Sprites** | **SpriteGrid** | Efeitos → Visualizar (*Effects → View*) | Divide a seleção (ou a imagem) em linhas x colunas e pinta as células em xadrez com a cor primária e a secundária, com transparência. Ajuda a ver o espaço de cada sprite numa sprite sheet. |
| **Contorno Externo** | **Outline Object** | Efeitos → Objeto (*Effects → Object*) | Desenha uma borda **externa** no objeto da camada (PNG com fundo transparente), com as mesmas opções do Outline Object do BoltBait, mas com a cor primária do Paint.NET por padrão. Código próprio. |
| **Animation Preview** | **Animation Preview** | Efeitos → Visualizar (*Effects → View*) | Corta a imagem em colunas x linhas e toca os quadros numa janela, com intervalo em ms, zoom e botão para salvar GIF animado. |
| **Liquify** | **Liquify** | Efeitos → Distorção (*Effects → Distort*) | Ferramenta de deformação (Forward Warp). Código de terceiros (MIT), veja a seção de créditos abaixo. |

> The plugins are named in Portuguese inside Paint.NET; the English names above are for reference (and match the DLL names: `ContourErosion.dll`, `Skew.dll`, `Rotate.dll`, `ShapeFit.dll`, `InlineObject.dll`, `SpriteGrid.dll`, `Liquify.dll`, `OutlineObject.dll`, `AnimationPreview.dll`, `Curve.dll`).

### Erosão de Contorno (Contour Erosion)

- **Profundidade da erosão (px)**: 1 a 100.
- **Tipo de borda**: *Seco* (corte nítido) ou *Com blur* (degradê suave).
- **Suavização do contorno**: 0 a 20. Arredonda pontas e dentes de serra que a erosão forma; 0 desliga.

Funciona sobre a transparência da camada (alfa): precisa haver uma forma com fundo transparente. Usa um campo de distância com precisão de subpixel, então bordas com antialias não viram degraus.

### Inclinação (Skew)

- **Ângulo de inclinação**: roleta de -180° a 180°, dobrada para a faixa útil de -85° a 85°.
- **Eixo**: *Horizontal* (bordas verticais inclinam) ou *Vertical* (bordas horizontais inclinam).
- A inclinação é em torno do centro da seleção, com interpolação bilinear em alfa pré-multiplicado.
- O Paint.NET só deixa um efeito escrever dentro da seleção: o que sairia dela é cortado. Selecione uma área maior que a imagem para ter folga.

### Rotação (Rotate)

- **Ângulo de rotação**: roleta de -180° a 180°. Positivo gira no sentido anti-horário.
- **Pivô**: *Centro do objeto* (caixa dos pixels visíveis, bom para sprites com margem transparente) ou *Centro da seleção*.
- Mesma limitação da Inclinação: o que sair da seleção é cortado, então selecione uma área maior que a imagem.

### ShapeFit

Deforma o objeto da camada atual (os pixels visíveis) até a silhueta dele coincidir com a forma da seleção.

Único controle: **Fidelidade à forma (%)**, de 0 a 100 (padrão 100). Com **100%** o objeto é encaixado por completo; com **0%** nada muda (cópia exata do original); no meio o encaixe é parcial, e onde o objeto ainda não cobre a seleção o resultado fica transparente (nenhum pixel é pintado ou inventado). O encaixe é calculado uma vez por camada e seleção, então o slider só interpola e a prévia é ao vivo.

**Fluxo recomendado (não destrutivo):**

1. Com o objeto numa camada, crie uma **camada nova vazia acima dela** e deixe-a selecionada.
2. Faça uma seleção com a forma de destino (sem seleção, o alvo é a camada inteira).
3. Efeitos → Distorção → ShapeFit.

Como a camada atual está vazia, o ShapeFit pega o objeto da **camada mais próxima abaixo** que tenha conteúdo e escreve o resultado na camada nova. O original fica intacto na camada de baixo: esconda ou apague essa camada se não quiser vê-lo.

**Se o objeto estiver na própria camada atual**, ele é usado de lá, mas o que estiver fora da seleção fica como estava: um efeito do Paint.NET só escreve dentro da seleção. Para ficar só com o resultado, depois de aplicar use `Ctrl+I` (inverter seleção) e `Delete`.

Como funciona: alinha o objeto à seleção pelos momentos (centro, escala e eixos) e depois registra as duas silhuetas com um warp não-rígido de baixa distorção, feito em campos de distância com sinal, da escala grossa para a fina, com relaxamento ARAP (penaliza esticar e cisalhar, não girar). O código do algoritmo é puro (`src/ShapeFit/ShapeRegistration.cs`) e tem testes em `src/ShapeFit.Tests`.

### Contorno Interno (Inline Object)

Borda interna da área selecionada: **Espessura (px)**, **Cor** (padrão: cor primária atual), **Antialias** e **Raio de blur**. A prévia é calculada por blocos, em tempo real. Limitação: partes da seleção mais finas que ~4 px podem perder a borda.

### Grade de Sprites (SpriteGrid)

- **Linhas** e **Colunas**: de 1 a 1000 (padrão 1).
- **Transparência (%)**: de 0 a 100 (padrão 50).

Se a área não divide certinho em linhas x colunas, um aviso aparece depois do OK (o efeito é aplicado mesmo assim). A grade ocupa a caixa da seleção (ou a imagem toda, sem seleção); a primeira célula usa a cor primária e as seguintes alternam com a secundária. O efeito **substitui** os pixels da seleção, então use numa camada limpa.
### Contorno Externo (Outline Object)

Borda por fora do objeto da camada, desenhada atrás dele: **Espessura (px)**, **Cor** (padrão: cor primária atual), **Suavizar bordas** e **Desfoque**. Funciona sobre a transparência da camada, então precisa de espaço transparente em volta do objeto (um efeito só escreve dentro da seleção). Escrito do zero, com as mesmas opções do Outline Object do BoltBait; só não usa código dele.

### Animation Preview

Não altera a imagem: abre uma janela que corta a seleção (ou a camada) em **colunas x linhas** e toca os quadros em loop, da esquerda para a direita e de cima para baixo. Na lateral: colunas, linhas, intervalo entre quadros (ms), zoom (ou ajustar à janela) e pausar. **Salvar GIF** grava um GIF animado em loop (paleta de até 255 cores, transparência só opaca ou total, atraso em centésimos de segundo). Aplicar o efeito de novo com a janela aberta só troca a imagem dela.
### Curvar (Curve)

- **Curvatura**: de -360° a 360° (padrão 90°). Positivo faz um arco "∩" (as pontas descem), negativo faz "∪". Com 0° não muda nada.
- **Eixo do arco**: *Centro do objeto* (caixa dos pixels visíveis, bom para texto com margem) ou *Centro da seleção*.
- A largura do objeto ocupa o arco e o comprimento da linha de centro é preservado; cada letra gira junto com o arco.
- Ao curvar, o objeto ocupa mais altura. Como um efeito só escreve dentro da seleção, selecione uma área maior que o objeto, com folga em cima e embaixo.
## Créditos

O **Liquify** vem de [Liquify do pyrochild plugin pack](https://github.com/bsneeze/pdn-pyrochild-plugin-pack) (Zach Walker, licença MIT, texto em src/pdn-liquify/LICENSE), portado para .NET 11 / Paint.NET 5.2.

## Instalação (usar o plugin)

1. Baixe o `PaintNET-Plugins.zip` da [última release](../../releases/latest).
2. Extraia o zip. Ele traz uma pasta `Effects` com todas as DLLs.
3. Copie o conteúdo de `Effects` para a pasta `Effects` do Paint.NET, normalmente `C:\Program Files\Paint.NET\Effects` (precisa de permissão de administrador).
4. Se o Windows bloquear as DLLs, clique com o botão direito em cada uma → Propriedades → marque **Desbloquear**.
5. Reinicie o Paint.NET.

A release é gerada automaticamente a partir da pasta [`dlls/`](dlls/) a cada alteração na `main`.

> Requer Paint.NET 5.2 ou compatível (alvo `net11.0`). Em versões muito diferentes a API pode ter mudado.

## Compilar (desenvolvimento)

Requisitos: [.NET 11 SDK](https://dotnet.microsoft.com/download) e o Paint.NET instalado.

1. Copie `.env.example` para `.env` e ajuste o caminho do seu Paint.NET:
   ```
   PAINT_NET_PATH="C:\Program Files\Paint.NET"
   ```
2. Rode:
   ```powershell
   .\deploy.ps1                       # compila tudo
   .\deploy.ps1 -Project ContourErosion
   ```
   O script compila, copia a DLL para `dlls\` e instala em `$PAINT_NET_PATH\Effects` (pede elevação/UAC se preciso).

Novos plugins ficam em `src\<Nome>\<Nome>.csproj`; as referências à API do Paint.NET vêm de `Directory.Build.props`.
