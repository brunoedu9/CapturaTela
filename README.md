<div align="center">

<img src="CapturaTela/Assets/logo.png" alt="CapturaTela" width="120"/>

# CapturaTela

**Captura de tela para Windows com editor, mascaramento de dados e OCR.**

Capture uma área ou a tela inteira, anote, esconda informações sensíveis
e extraia o texto da imagem — tudo localmente, sem internet.

![Windows](https://img.shields.io/badge/Windows-10%202004%2B%20%7C%2011-0078D4?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-5C2D91)
![Versão](https://img.shields.io/badge/vers%C3%A3o-1.2.0-2563EB)

</div>

---

## Sumário

- [Visão geral](#visão-geral)
- [Funcionalidades](#funcionalidades)
- [Instalação](#instalação)
- [Como usar](#como-usar)
- [Desenvolvimento](#desenvolvimento)
- [Gerando o instalador](#gerando-o-instalador)
- [Estrutura do projeto](#estrutura-do-projeto)
- [Arquitetura](#arquitetura)
- [Limitações conhecidas](#limitações-conhecidas)
- [Roadmap](#roadmap)

---

## Visão geral

O **CapturaTela** fica em segundo plano, na bandeja do Windows, e é acionado pelo atalho
**`Ctrl + Shift + S`**. Depois de selecionar a área, a imagem é copiada automaticamente
para a área de transferência e aberta no editor.

<div align="center">
  <img src="docs/images/editor.png" alt="Editor do CapturaTela" width="900"/>
  <br/>
  <sub>Editor com ferramentas de anotação, privacidade, recorte e zoom</sub>
</div>

---

## Funcionalidades

### Captura

| Recurso | Descrição |
|---|---|
| **Selecionar área** | Arraste para selecionar; depois **ajuste pelas alças**, mova a área ou use as setas do teclado. Confirme com `Enter`, duplo clique ou *Capturar* |
| **Ações na seleção** | Direto na barra da seleção: *Copiar*, *Salvar*, *Texto* e *Fixar* — sem passar pelo editor |
| **Lupa** | Mostra os pixels sob o cursor, a posição exata e a cor, para acertar bordas |
| **Capturar janela** | Passe o mouse: a janela sob o cursor fica destacada; um clique captura só ela |
| **Capturar texto** | `Ctrl + Shift + X`: selecione e o texto (OCR) vai direto para a área de transferência |
| **Repetir última área** | Captura de novo a mesma região da tela (botão e menu da bandeja) |
| **Tela inteira** | Captura todos os monitores de uma vez |
| **Ações rápidas** | Opcional: em vez de abrir o editor, aparece um aviso com *Editar*, *Salvar*, *Copiar texto* e *Fixar* |
| **Fixar na tela** | Deixa a imagem flutuando por cima das outras janelas (arraste, roda do mouse para zoom) |
| **Salvar automaticamente** | Cada captura finalizada é salva numa pasta escolhida, em PNG ou JPG |
| **Histórico** | As últimas 30 capturas ficam guardadas no computador, com miniaturas na janela principal |
| **Bandeja do Windows** | Fechar a janela mantém o app ativo; menu com captura, texto, repetir, abrir e sair |
| **Iniciar com o Windows** | Opcional; inicia direto na bandeja, sem abrir janela |
| **Instância única** | Abrir o app de novo só traz a janela existente — nunca duas cópias |
| **Vários monitores** | DPI por monitor: funciona certo mesmo com escalas diferentes (ex.: 150% e 100%) |
| **Atualização automática** | Procura novas versões no GitHub, baixa em segundo plano e instala ao reiniciar |
| **Tema claro/escuro** | A janela principal acompanha o tema do Windows, inclusive se ele mudar com o app aberto |

### Editor

| Grupo | Ferramentas |
|---|---|
| **Desenho** | Caneta, Marca-texto, Retângulo, Elipse, Seta, Texto e **Passos** (círculos numerados 1, 2, 3… automaticamente) |
| **Privacidade** | **Ocultar** (tarja de cor sólida), **Mascarar** (mosaico em 4 níveis) e **Mascarar dados**: encontra CPF, CNPJ, e-mail, telefone e cartão no texto e aplica o mosaico sozinho |
| **Imagem** | **Recortar** (não destrutivo, com *Desfazer recorte*) e **Zoom** (botões, `Ctrl + roda do mouse` e *Ajustar*) |
| **Cor** | Paleta, seletor completo (HSV), código hex/RGB, cores recentes e **conta-gotas** com lupa pixel a pixel |
| **Edição** | **Selecionar** para mover ou apagar marcações; Desfazer/Refazer para tudo (inclusive mover, apagar, limpar e recortar) |
| **Texto** | Tamanho da fonte e negrito |
| **Exportar** | Copiar, Fixar, Salvar (PNG ou JPG) e Novo print |
| **Preferências** | Cor, espessura, nível do mosaico e última pasta usada ficam lembrados |

### OCR — Extrair texto

- Usa o **OCR nativo do Windows** (`Windows.Media.Ocr`): funciona offline e sem bibliotecas externas.
- Reconhece no idioma configurado no Windows (ex.: Português).
- Áreas **ocultadas ou mascaradas não aparecem** no texto extraído.
- O resultado abre numa janela editável, para corrigir antes de copiar.

### Privacidade

- O mosaico é gerado a partir da média de cor de cada bloco e **substitui** os pixels
  originais na imagem exportada — não é um filtro reversível.
- Nada é enviado para a internet: captura, edição e OCR acontecem no seu computador.
- A cópia automática feita logo após a captura (ainda sem máscaras) **não entra no histórico
  do `Win + V`**. Ao fechar o editor com alterações, ela é trocada pela versão editada.
- *Mascarar dados* valida os dígitos de CPF, CNPJ e cartão para não esconder qualquer número.

---

## Instalação

1. Baixe o `CapturaTela-Setup-<versão>.exe`.
2. Execute o instalador. Ele **não pede permissão de administrador** e já inclui o .NET —
   não é preciso instalar mais nada.
3. Escolha, se quiser, criar atalho na área de trabalho e iniciar com o Windows.

> [!NOTE]
> Como o instalador ainda não tem assinatura digital, o Windows pode exibir o aviso
> *"O Windows protegeu o computador"*. Clique em **Mais informações → Executar assim mesmo**.

**Requisitos:** Windows 10 versão 2004 (build 19041) ou mais novo, 64 bits.

**Desinstalar:** *Configurações → Aplicativos → Aplicativos instalados → CapturaTela*.
A inicialização automática também é removida.

---

## Como usar

1. Pressione **`Ctrl + Shift + S`** (ou clique em *Selecionar área*).
2. Arraste sobre a região — ou clique numa janela para capturar só ela.
3. Ajuste a seleção pelas alças, se precisar, e confirme com **`Enter`** ou duplo clique.
4. A imagem já está copiada: cole com `Ctrl + V`, ou edite e finalize com **Copiar** ou **Salvar**.

### Atalhos

| Onde | Atalho | Ação |
|---|---|---|
| Qualquer lugar | `Ctrl + Shift + S` | Nova captura de área |
| Qualquer lugar | `Ctrl + Shift + X` | Capturar texto (OCR direto para a área de transferência) |
| Seleção | `Enter` / duplo clique | Capturar a área |
| Seleção | Setas / `Shift` + setas | Mover / redimensionar 1 pixel |
| Seleção | `C` / `S` / `T` / `F` | Copiar / salvar / copiar texto / fixar |
| Seleção | `L` | Mostrar/esconder a lupa |
| Seleção | `Esc` / botão direito | Cancelar / desfazer a seleção |
| Editor | `Ctrl + Z` / `Ctrl + Y` | Desfazer / refazer |
| Editor | `Ctrl + C` / `Ctrl + S` / `Ctrl + T` | Copiar / salvar / fixar na tela |
| Editor | `Ctrl + roda`, `Ctrl + +` / `Ctrl + -` | Zoom |
| Editor | `Ctrl + 0` / `Ctrl + 1` | Ajustar à janela / tamanho real |
| Editor | `P` `H` `R` `E` `A` `T` `N` `O` `M` `X` | Caneta, Marca-texto, Retângulo, Elipse, Seta, Texto, Passos, Ocultar, Mascarar, Recortar |
| Editor | `V`, depois `Delete` | Selecionar marcação, apagar |
| Editor | `I` | Conta-gotas |
| Imagem fixada | Duplo clique / `Esc` | Fechar |
| Texto extraído | `Ctrl + Enter` | Copiar tudo e fechar |

### Dicas

- **Passos:** depois de *Desfazer*, a numeração continua do número certo.
- **Mascarar:** para dados sensíveis (CPF, senhas, cartões) prefira o nível **Médio** ou mais forte.
- **Mascarar dados:** confira o resultado — o OCR pode não reconhecer textos muito pequenos ou estilizados.
  Use *Desfazer* para remover uma máscara.
- **Recortar:** copiar, salvar e OCR usam apenas a área recortada; as anotações fora dela são mantidas
  e voltam a aparecer em *Desfazer recorte*.

---

## Desenvolvimento

### Pré-requisitos

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Opcional: Visual Studio 2026 com a carga de trabalho *Desenvolvimento para desktop com .NET*

```powershell
winget install Microsoft.DotNet.SDK.10
```

### Executar

```powershell
git clone https://github.com/brunoedu9/CapturaTela.git
cd CapturaTela
dotnet run --project CapturaTela/CapturaTela.csproj
```

Ou abra `CapturaTela.slnx` no Visual Studio e pressione **F5**.

> O app inicia na bandeja quando recebe o argumento `--minimized`
> (é assim que ele é aberto junto com o Windows).

---

## Gerando o instalador

Pré-requisito adicional (uma vez):

```powershell
winget install JRSoftware.InnoSetup
```

Na raiz do repositório:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
```

O script:

1. publica o app em `Release`, `win-x64`, **self-contained** (com o .NET embutido);
2. compila `installer/CapturaTela.iss` com o Inno Setup.

Resultado: `artifacts/installer/CapturaTela-Setup-<versão>.exe`

### Publicar uma nova versão

1. Aumente `<Version>` em [`CapturaTela/CapturaTela.csproj`](CapturaTela/CapturaTela.csproj) (ex.: `1.1.0`).
2. Rode o `build-installer.ps1` novamente.
3. Em **[brunoedu9/capturatela-releases](https://github.com/brunoedu9/capturatela-releases)**
   (repositório **público**, só para os instaladores), crie uma release com a tag `v1.1.0`
   e anexe o `CapturaTela-Setup-1.1.0.exe`.

Pronto: os apps instalados encontram a versão nova sozinhos.

Instalar a nova versão por cima **atualiza** a anterior (o `AppId` do instalador é fixo —
não o altere). O instalador fecha o CapturaTela automaticamente, mesmo que esteja na bandeja.

### Como funciona a atualização automática

- Ao abrir e a cada 6 horas, o app consulta a última release de `capturatela-releases`.
- Havendo versão nova, baixa o instalador em segundo plano e confere o **SHA-256** informado pelo GitHub.
- Avisa na bandeja e em *Configurações → Atualizações*. A instalação é silenciosa: ao clicar em
  **Reiniciar e atualizar** (ou ao sair do app), o instalador roda e o app volta já atualizado.
- Se o app abrir de novo na versão antiga, ele avisa que a instalação foi bloqueada
  (no Windows 11, normalmente pelo *Controle Inteligente de Aplicativos*).
- Fora do instalador (Visual Studio, pasta publicada) o app só avisa e abre a página de download.
- Registro para diagnóstico: `%LOCALAPPDATA%\CapturaTela\logs\atualizacao.log`.
- Para testar com outro servidor, defina `CAPTURATELA_UPDATE_URL` com uma URL que devolva
  o mesmo JSON da API `releases/latest` do GitHub.

---

## Estrutura do projeto

```
CapturaTela/
├── CapturaTela.slnx               Solução
├── build-installer.ps1            Publica o app e gera o instalador
├── installer/
│   └── CapturaTela.iss            Script do instalador (Inno Setup)
├── docs/images/                   Imagens deste README
└── CapturaTela/
    ├── App.xaml(.cs)              Inicialização, instância única, bandeja, atalhos e atualizações
    ├── MainWindow.xaml(.cs)       Janela principal, fluxo de captura e histórico
    ├── CaptureOverlay.xaml(.cs)   Seleção de área (alças, lupa, destaque de janela)
    ├── EditorWindow.xaml(.cs)     Editor de imagem
    ├── QuickActionsWindow.xaml    Aviso de ações rápidas após a captura
    ├── PinWindow.xaml(.cs)        Imagem fixada na tela
    ├── OcrResultWindow.xaml(.cs)  Janela do texto extraído
    ├── app.manifest               DPI por monitor (Per-Monitor V2)
    ├── Services/
    │   ├── ScreenCapture.cs       Captura GDI de todos os monitores
    │   ├── WindowFinder.cs        Janelas e monitores sob o cursor
    │   ├── ClipboardHelper.cs     Área de transferência (fora do histórico do Win + V)
    │   ├── ImageStore.cs          PNG/JPG, salvamento automático e histórico
    │   ├── SettingsService.cs     Preferências (%LOCALAPPDATA%\CapturaTela\settings.json)
    │   ├── SensitiveDataDetector.cs  CPF, CNPJ, e-mail, telefone e cartão
    │   ├── GlobalHotkeyService.cs Atalhos globais (RegisterHotKey)
    │   ├── TrayIconService.cs     Ícone e menu da bandeja
    │   ├── StartupService.cs      Iniciar com o Windows (registro HKCU\…\Run)
    │   ├── OcrService.cs          OCR nativo do Windows (texto e posição das palavras)
    │   ├── UpdateService.cs       Atualização automática (GitHub Releases)
    │   └── DarkTitleBar.cs        Barra de título escura (DWM)
    ├── Themes/
    │   └── DarkControls.xaml      ComboBox e barras de rolagem no tema escuro
    └── Assets/
        ├── logo.png
        └── logo.ico               Ícone do executável, janelas e bandeja
```

---

## Arquitetura

**Tecnologias:** C# · .NET 10 · WPF · WinForms (somente `NotifyIcon`) · Win32/GDI · Windows Runtime (OCR)

```mermaid
flowchart LR
    A[Atalhos / Bandeja / Botões] --> B[MainWindow.RequestCapture]
    B --> C[Esconde a janela]
    C --> D[Captura GDI de todos os monitores]
    D --> E[CaptureOverlay<br/>área, janela ou texto]
    E -->|texto| T[OCR → área de transferência]
    E --> F[Área de transferência]
    F --> G[Editor ou Ações rápidas]
    G --> H[Salvar automático / Histórico]
```

Pontos principais:

- **Fluxo de captura único** — todos os pontos de entrada (atalho, bandeja, botões e *Novo print*)
  passam por `MainWindow.RequestCapture`, que decide no final se a janela principal deve reaparecer.
  Assim ela nunca entra no print e continua escondida quando a captura vem da bandeja.
- **Editor não destrutivo** — a imagem original nunca é alterada. As anotações ficam numa camada
  separada; o recorte só muda a área visível. A imagem final é montada na hora de copiar/salvar,
  sempre em tamanho real (independente do zoom).
- **OCR com privacidade** — o reconhecimento usa a captura original (sem setas e textos do editor),
  mas com as áreas ocultadas e mascaradas cobertas.

---

## Limitações conhecidas

- Os atalhos globais são fixos (`Ctrl + Shift + S` e `Ctrl + Shift + X`).
- *Mascarar dados* depende do OCR: textos muito pequenos ou com fontes estilizadas podem passar.
- O instalador não é assinado digitalmente (aviso do SmartScreen).

---

## Roadmap

- [x] Instância única
- [x] Atalhos de teclado no editor
- [x] Monitores com escalas diferentes (DPI por monitor)
- [x] Capturar uma janela específica
- [x] Ajustar a seleção e lupa com coordenadas
- [x] Capturar texto direto (OCR rápido) e repetir a última área
- [x] Ações rápidas, fixar na tela, salvamento automático e histórico
- [x] Mascaramento automático de CPF, CNPJ, e-mail, telefone e cartão
- [x] Lembrar preferências do editor
- [ ] Captura com atraso (3, 5 ou 10 segundos)
- [ ] Atalhos globais configuráveis
- [ ] Marca d'água (já prevista nas configurações)
- [x] Recorte incluído no *Desfazer*
- [x] Selecionar, mover e apagar marcações
- [x] Ícones no editor, tema claro/escuro, boas-vindas e acessibilidade
- [ ] Notificações nativas do Windows (com botões)
