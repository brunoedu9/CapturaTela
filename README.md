<div align="center">

<img src="CapturaTela/Assets/logo.png" alt="CapturaTela" width="110"/>

# CapturaTela

**Captura de tela para Windows com editor, mascaramento de dados e OCR.**

Capture uma área, uma janela ou a tela inteira, anote, esconda informações sensíveis
e extraia o texto da imagem — tudo no seu computador, sem internet.

![Windows](https://img.shields.io/badge/Windows-10%202004%2B%20%7C%2011-0078D4?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-5C2D91)
![Versão](https://img.shields.io/badge/vers%C3%A3o-1.5.0-2563EB)

[![Baixar o instalador](https://img.shields.io/badge/%E2%AC%87%20Baixar%20o%20instalador-capturatela--releases-16A34A?style=for-the-badge)](https://github.com/brunoedu9/capturatela-releases/releases/latest)

<br/>

<img src="docs/images/demo.gif" alt="Demonstração do CapturaTela" width="860"/>

<sub>Seleção com destaque de janela → ajuste e ações → editor → mascaramento automático → texto extraído</sub>

</div>

---

## Sumário

- [Destaques](#destaques)
- [Funcionalidades](#funcionalidades)
- [Instalação](#instalação)
- [Como usar](#como-usar)
- [Privacidade e dados](#privacidade-e-dados)
- [Desenvolvimento](#desenvolvimento)
- [Gerando e publicando uma versão](#gerando-e-publicando-uma-versão)
- [Estrutura do projeto](#estrutura-do-projeto)
- [Arquitetura](#arquitetura)
- [Limitações conhecidas](#limitações-conhecidas)
- [Roadmap](#roadmap)

---

## Destaques

- ⚡ **Rápido:** `Ctrl + Shift + S` de qualquer programa; copie, salve ou fixe direto na seleção.
- 🎯 **Preciso:** alças de ajuste, lupa com coordenadas e captura de janela com um clique.
- 🔒 **Privado:** mosaico em 4 níveis e **detecção automática** de CPF, CNPJ, e-mail, telefone e cartão.
- 🔤 **Texto em um atalho:** `Ctrl + Shift + X` lê o texto (OCR) e mostra numa janela, já copiado.
- 🧭 **Gravador de passos:** faça a tarefa e receba um **PDF passo a passo** com prints e descrições — revisado e com dados mascarados.
- 🔄 **Sempre atualizado:** encontra e instala novas versões sozinho.

<div align="center">
  <img src="docs/images/editor.png" alt="Editor do CapturaTela" width="860"/>
  <br/>
  <sub>Editor: ferramentas de desenho, privacidade, recorte, cor e zoom</sub>
</div>

---

## Funcionalidades

### Captura

| Recurso | Descrição |
|---|---|
| **Selecionar área** | Arraste para selecionar; depois **ajuste pelas alças**, mova a área ou use as setas. Confirme com `Enter`, duplo clique ou *Capturar* |
| **Ações na seleção** | Na barra da seleção: *Copiar*, *Salvar*, *Texto* e *Fixar* — sem passar pelo editor |
| **Lupa** | Pixels ampliados sob o cursor, posição exata e cor (tecla `L` esconde) |
| **Capturar janela** | A janela sob o cursor fica destacada; um clique captura só ela |
| **Capturar texto** | `Ctrl + Shift + X`: o texto vai para a área de transferência e abre numa janela para conferir |
| **Repetir última área** | Captura de novo a mesma região (botão e menu da bandeja) |
| **Tela inteira** | Todos os monitores de uma vez — inclusive com escalas diferentes (150% e 100%) |
| **Ações rápidas** | Opcional: em vez do editor, um aviso com *Editar*, *Salvar*, *Copiar texto* e *Fixar* |
| **Fixar na tela** | A imagem flutua por cima das outras janelas (arraste, roda do mouse para zoom) |
| **Salvar automaticamente** | Cada captura finalizada vai para uma pasta, em PNG ou JPG |
| **Histórico** | As últimas 30 capturas, com data e ações rápidas nas miniaturas |

### Editor

| Grupo | Ferramentas |
|---|---|
| **Desenho** | Caneta, Marca-texto, Retângulo, Elipse, Seta, Texto (tamanho e negrito) e **Passos** (1, 2, 3… automáticos) |
| **Privacidade** | **Ocultar** (tarja), **Mascarar** (mosaico em 4 níveis) e **Mascarar dados** (detecção automática) |
| **Edição** | **Selecionar** para mover ou apagar marcações; Desfazer/Refazer para tudo — inclusive mover, apagar, limpar e recortar |
| **Imagem** | **Recortar** sem perder as anotações e **Zoom** (100% = pixel real em qualquer escala) |
| **Cor** | Paleta, seletor completo (HSV), hex/RGB, cores recentes e **conta-gotas** com lupa |
| **Exportar** | Copiar, Fixar, Salvar (PNG ou JPG), Extrair texto e Novo print |

Cor, espessura, nível do mosaico, tamanho do texto e a última pasta usada ficam lembrados.

### Gravador de passos

Substituto moderno do *Gravador de Passos* do Windows (`psr.exe`, descontinuado pela Microsoft):

1. Clique em **Gravar passos** (janela principal, ícone perto do relógio ou `Ctrl + Shift + F8`),
   espere a contagem de 3 segundos e faça a tarefa normalmente.
2. **Cada clique vira um passo**, com o print da janela e o local do clique destacado, e uma
   descrição automática — ex.: *Clique no botão “Salvar” na janela “Bloco de Notas”*.
   Menus viram caminho (*Clique em “Arquivo › Salvar como…”*), **arrastar** vira um passo com seta
   (*Arraste “Cartão A” até “Concluído”*) e atalhos e teclas como Enter também viram passos.
3. Em **Concluir**, abre a **revisão do procedimento**: título, introdução, texto e observação de cada passo,
   reordenar, excluir, editar as imagens no editor e **mascarar dados em todos os passos**.
4. **Gerar PDF**: documento A4 com passos numerados, prints e numeração de páginas.

- **O texto digitado não é gravado por padrão** — o passo diz só “Digite o texto no campo …”. Se quiser,
  ligue **Registrar o que eu digitar** (⚙) e o passo dirá *Preencha o campo “Nome” com “Maria”*.
  **Campos de senha nunca são lidos** (“Digite a senha”).
- **Sem ruído:** cliques repetidos no mesmo lugar, cliques em área vazia da área de trabalho e cliques só para
  trazer uma janela para frente são descartados. A **rolagem da página** pode virar passo (opcional, em ⚙).
- A barra de gravação **não aparece nos prints**, confirma cada passo (“Passo 5 registrado”) e **recolhe para
  uma pílula discreta** quando o mouse sai (passe o mouse para ver os botões). Nela: **↶** desfaz o último passo,
  **Comentário** escreve uma observação na hora, **⚙** opções (texto digitado, rolagem, tela inteira),
  **Pausar** (`Ctrl + Shift + F9`), **Concluir** (`Ctrl + Shift + F10`) e **Cancelar**.
- Gravações longas ficam leves: os prints são guardados compactados e a revisão usa miniaturas.
- Por padrão, cada print mostra só a janela clicada (menus incluem a janela principal), para ficar legível no PDF.
- **Revisão em duas colunas:** lista com miniaturas (arraste para reordenar) e o passo selecionado em destaque;
  **+ Seção** insere títulos sem print; **Zoom no clique** recorta cada print em volta do clique.
- **Rascunho automático:** se o app fechar antes do PDF, ele oferece continuar de onde parou.

### Texto extraído (OCR)

- **OCR nativo do Windows** (`Windows.Media.Ocr`): offline, no idioma configurado no Windows.
- O resultado abre numa janela com a **imagem de origem**, o **texto editável** e a contagem
  de linhas, palavras e caracteres.
- **Copiar texto** (seleção ou tudo) e **Copiar em uma linha** (junta as linhas — ótimo para formulários).
- Áreas **ocultadas ou mascaradas não aparecem** no texto.

### No dia a dia

- **Bandeja do Windows:** fechar a janela mantém o app ativo; menu com captura, texto, repetir, abrir e sair.
- **Iniciar com o Windows** (opcional), direto na bandeja.
- **Instância única:** abrir o app de novo só traz a janela existente.
- **Tema claro ou escuro**, seguindo o Windows — e trocando na hora se o tema mudar.
- **Acessibilidade:** navegação por `Tab` com foco visível, bom contraste e nomes para leitores de tela.

---

## Instalação

1. Baixe o `CapturaTela-Setup-<versão>.exe` na **[página de versões](https://github.com/brunoedu9/capturatela-releases/releases/latest)**.
2. Execute o instalador: ele **não pede administrador** e já inclui o .NET.
3. Opcional: atalho na área de trabalho e iniciar com o Windows.

> [!NOTE]
> Como o instalador ainda não tem assinatura digital, o Windows pode mostrar
> *"O Windows protegeu o computador"*. Clique em **Mais informações → Executar assim mesmo**.

**Requisitos:** Windows 10 versão 2004 (build 19041) ou mais novo, 64 bits.

**Atualizações:** chegam sozinhas — o app avisa na bandeja; clique em **Reiniciar e atualizar**.
Também dá para verificar em *Configurações → Atualizações*.

**Desinstalar:** *Configurações → Aplicativos → Aplicativos instalados → CapturaTela*.

---

## Como usar

1. Pressione **`Ctrl + Shift + S`** (ou clique em *Selecionar área*).
2. Arraste sobre a região — ou clique numa janela para capturar só ela.
3. Ajuste pelas alças, se precisar, e escolha: **Copiar**, **Salvar**, **Texto**, **Fixar** ou **Capturar** (abre o editor).
4. A imagem já está na área de transferência: é só colar com `Ctrl + V`.

### Atalhos

| Onde | Atalho | Ação |
|---|---|---|
| Qualquer lugar | `Ctrl + Shift + S` | Nova captura de área |
| Qualquer lugar | `Ctrl + Shift + X` | Capturar texto |
| Seleção | `Enter` / duplo clique | Capturar |
| Seleção | `C` / `S` / `T` / `F` | Copiar / salvar / texto / fixar |
| Seleção | Setas / `Shift` + setas | Mover / redimensionar 1 pixel |
| Seleção | `L` | Mostrar ou esconder a lupa |
| Seleção | `Esc` / botão direito | Cancelar / desfazer a seleção |
| Editor | `Ctrl + Z` / `Ctrl + Y` | Desfazer / refazer |
| Editor | `Ctrl + C` / `Ctrl + S` / `Ctrl + T` | Copiar / salvar / fixar |
| Editor | `Ctrl + roda`, `Ctrl + +` / `Ctrl + -` | Zoom |
| Editor | `Ctrl + 0` / `Ctrl + 1` | Ajustar à janela / tamanho real |
| Editor | `V` `P` `H` `R` `E` `A` `T` `N` `O` `M` `X` | Selecionar, Caneta, Marca-texto, Retângulo, Elipse, Seta, Texto, Passos, Ocultar, Mascarar, Recortar |
| Editor | `Delete` / `Esc` | Apagar / desmarcar a marcação selecionada |
| Editor | `I` | Conta-gotas |
| Imagem fixada | Duplo clique / `Esc` | Fechar |
| Texto extraído | `Ctrl + Enter` | Copiar tudo e fechar |
| Gravação de passos | `Ctrl + Shift + F8` | Começar a gravar passos (de qualquer lugar) |
| Gravação de passos | `Ctrl + Shift + F9` / `Ctrl + Shift + F10` | Pausar ou continuar / concluir e revisar |
| Revisão de passos | Arrastar, `Alt + ↑/↓`, `Delete` | Reordenar / excluir passos |

### Dicas

- **Mascarar:** para dados sensíveis, prefira o nível **Médio** ou mais forte.
- **Mascarar dados:** confira o resultado — o OCR pode não ler textos muito pequenos ou estilizados.
  Use *Desfazer* para remover uma máscara.
- **Recortar:** copiar, salvar e OCR usam só a área recortada; `Ctrl + Z` (ou *Desfazer recorte*) volta tudo.
- **Passos:** depois de *Desfazer*, a numeração continua do número certo.

---

## Privacidade e dados

- Nada é enviado para a internet: captura, edição e OCR acontecem no seu computador.
  A única conexão é a verificação de atualizações no GitHub.
- O mosaico **substitui** os pixels originais na imagem exportada — não é um filtro reversível.
- A cópia automática logo após a captura (ainda sem máscaras) **não entra no histórico do `Win + V`**;
  ao fechar o editor com alterações, ela é trocada pela versão editada.
- *Mascarar dados* valida os dígitos de CPF, CNPJ e cartão para não esconder qualquer número.
- Os PNGs salvos não levam metadados pessoais (nem data, usuário ou programa capturado).

Arquivos locais, em `%LOCALAPPDATA%\CapturaTela`:

| Pasta / arquivo | Conteúdo |
|---|---|
| `settings.json` | Preferências |
| `history\` | Últimas 30 capturas (pode ser desligado ou limpo na aba *Histórico*) |
| `logs\atualizacao.log` | Registro das atualizações automáticas |
| `updates\` | Instalador baixado, até ser instalado |

---

## Desenvolvimento

**Pré-requisitos:** [.NET 10 SDK](https://dotnet.microsoft.com/download)
(opcional: Visual Studio 2026 com *Desenvolvimento para desktop com .NET*).

```powershell
winget install Microsoft.DotNet.SDK.10
git clone https://github.com/brunoedu9/CapturaTela.git
cd CapturaTela
dotnet run --project CapturaTela/CapturaTela.csproj
```

Ou abra `CapturaTela.slnx` no Visual Studio e pressione **F5**.

> Com `--minimized`, o app inicia direto na bandeja (é assim que ele abre com o Windows).

---

## Gerando e publicando uma versão

Pré-requisitos (uma vez): `winget install JRSoftware.InnoSetup` e o [GitHub CLI](https://cli.github.com/) com login (`gh auth login`).

1. Aumente `<Version>` em [`CapturaTela/CapturaTela.csproj`](CapturaTela/CapturaTela.csproj).
2. Gere o instalador (publica *self-contained* e compila `installer/CapturaTela.iss`):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
   ```

   Resultado: `artifacts/installer/CapturaTela-Setup-<versão>.exe`

3. Publique em **[capturatela-releases](https://github.com/brunoedu9/capturatela-releases)**
   (repositório público, só com os instaladores):

   ```powershell
   gh release create vX.Y.Z artifacts\installer\CapturaTela-Setup-X.Y.Z.exe --repo brunoedu9/capturatela-releases --title "CapturaTela X.Y.Z" --notes "..."
   ```

Pronto: os apps instalados encontram a versão nova sozinhos. Instalar por cima **atualiza** a anterior
(o `AppId` do instalador é fixo — não o altere).

### Como funciona a atualização automática

- Ao abrir e a cada 6 horas, o app consulta a última release de `capturatela-releases`.
- Havendo versão nova, baixa o instalador em segundo plano e confere o **SHA-256** informado pelo GitHub.
- Avisa na bandeja e em *Configurações → Atualizações*. Ao clicar em **Reiniciar e atualizar**
  (ou ao sair do app), o instalador roda em silêncio e o app volta já atualizado.
- Se o app abrir de novo na versão antiga, ele avisa que a instalação foi bloqueada
  (no Windows 11, normalmente pelo *Controle Inteligente de Aplicativos*).
- Fora do instalador (Visual Studio, pasta publicada) o app só avisa e abre a página de download.
- Para testar com outro servidor, defina `CAPTURATELA_UPDATE_URL` com uma URL que devolva
  o mesmo JSON da API `releases/latest` do GitHub.

---

## Estrutura do projeto

```
CapturaTela/
├── CapturaTela.slnx                 Solução
├── build-installer.ps1              Publica o app e gera o instalador
├── installer/CapturaTela.iss        Script do instalador (Inno Setup)
├── docs/images/                     Imagens e GIF deste README
└── CapturaTela/
    ├── App.xaml(.cs)                Inicialização, instância única, tema, bandeja, atalhos e atualizações
    ├── MainWindow.xaml(.cs)         Janela principal, fluxo de captura e histórico
    ├── CaptureOverlay.xaml(.cs)     Seleção (alças, lupa, destaque de janela, ações)
    ├── EditorWindow.xaml(.cs)       Editor de imagem
    ├── OcrResultWindow.xaml(.cs)    Janela do texto extraído
    ├── QuickActionsWindow.xaml(.cs) Aviso de ações rápidas após a captura
    ├── PinWindow.xaml(.cs)          Imagem fixada na tela
    ├── RecorderToolbarWindow.xaml   Barra flutuante da gravação de passos (fora dos prints)
    ├── StepsEditorWindow.xaml       Revisão do procedimento antes do PDF
    ├── app.manifest                 DPI por monitor (Per-Monitor V2)
    ├── Services/
    │   ├── ScreenCapture.cs         Captura GDI de todos os monitores
    │   ├── WindowFinder.cs          Janelas e monitores sob o cursor
    │   ├── OcrService.cs            OCR nativo (texto e posição das palavras)
    │   ├── SensitiveDataDetector.cs CPF, CNPJ, e-mail, telefone e cartão
    │   ├── SensitiveMasker.cs       Mosaico direto nas imagens (gravador de passos)
    │   ├── StepRecorder.cs          Gravador de passos (cliques, teclas, descrição automática)
    │   ├── ProcedurePdfExporter.cs  PDF do procedimento (gerador próprio, sem bibliotecas)
    │   ├── StepsDraftStore.cs       Rascunho automático do procedimento
    │   ├── ClipboardHelper.cs       Área de transferência (fora do histórico do Win + V)
    │   ├── ImageStore.cs            PNG/JPG, salvamento automático e histórico
    │   ├── SettingsService.cs       Preferências
    │   ├── ThemeService.cs          Tema claro/escuro da janela principal
    │   ├── DarkTitleBar.cs          Barra de título escura (DWM)
    │   ├── GlobalHotkeyService.cs   Atalhos globais (RegisterHotKey)
    │   ├── TrayIconService.cs       Ícone e menu da bandeja
    │   ├── StartupService.cs        Iniciar com o Windows (HKCU\…\Run)
    │   └── UpdateService.cs         Atualização automática (GitHub Releases)
    ├── Themes/
    │   ├── DarkControls.xaml        Controles escuros (editor e texto extraído)
    │   └── ThemedControls.xaml      Controles que seguem o tema (janela principal)
    └── Assets/                      logo.png e logo.ico
```

---

## Arquitetura

**Tecnologias:** C# · .NET 10 · WPF · WinForms (só `NotifyIcon`) · Win32/GDI/DWM · Windows Runtime (OCR)

```mermaid
flowchart LR
    A[Atalhos / Bandeja / Botões] --> B[MainWindow.RequestCapture]
    B --> C[Esconde a janela]
    C --> D[Captura GDI de todos os monitores]
    D --> E[CaptureOverlay<br/>área, janela ou texto]
    E -->|Texto| T[OCR → área de transferência<br/>+ janela de texto]
    E -->|Copiar / Salvar / Fixar| H[Salvar automático / Histórico]
    E -->|Capturar| G[Editor ou Ações rápidas]
    G --> H
```

- **Fluxo de captura único:** todos os pontos de entrada passam por `MainWindow.RequestCapture`,
  que decide no final se a janela principal reaparece — ela nunca entra no print.
- **Editor não destrutivo:** a imagem original nunca é alterada; anotações ficam numa camada separada,
  com histórico de ações (cada ação sabe se desfazer e refazer). A imagem final é montada ao exportar,
  sempre em tamanho real.
- **Pixels físicos:** a seleção é posicionada direto em pixels da tela (DPI por monitor), o que mantém
  tudo alinhado com monitores em escalas diferentes.
- **OCR com privacidade:** o reconhecimento usa a captura original, com as áreas ocultadas e mascaradas cobertas.

---

## Limitações conhecidas

- Os atalhos globais são fixos (`Ctrl + Shift + S` e `Ctrl + Shift + X`).
- *Mascarar dados* depende do OCR: textos muito pequenos ou com fontes estilizadas podem passar.
- O instalador não é assinado digitalmente (aviso do SmartScreen).

---

## Roadmap

**Próximos passos**

- [ ] Captura com atraso (3, 5 ou 10 segundos)
- [ ] Atalhos globais configuráveis
- [ ] Marca d'água (já prevista nas configurações)
- [ ] Notificações nativas do Windows (com botões)

**Já entregue**

- [x] Gravador de passos com revisão e PDF
- [x] Gravador: atalhos, desfazer/comentar na gravação, revisão em duas colunas, seções, zoom no clique e rascunho
- [x] Gravador: caminho do menu, arrastar, rolagem, texto digitado opcional, filtro de ruído, contagem, barra recolhível e atalho para iniciar
- [x] Seleção ajustável, lupa, captura de janela e ações direto na seleção
- [x] Capturar texto com janela de resultado, repetir última área, fixar na tela
- [x] Salvamento automático, histórico e preferências lembradas
- [x] Editor com ícones, Selecionar/mover/apagar e Desfazer para tudo (inclusive recorte)
- [x] Mascaramento automático de CPF, CNPJ, e-mail, telefone e cartão
- [x] Instância única, DPI por monitor, tema claro/escuro e acessibilidade
- [x] Atualização automática pelo GitHub Releases
