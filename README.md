# CapturaTela

Ferramenta de captura de tela para Windows (WPF / .NET 10): captura de área ou tela inteira,
editor com anotações, mascaramento, OCR, atalho global `Ctrl + Shift + S` e ícone na bandeja.

## Requisitos

- Windows 10 versão 2004 (19041) ou mais novo, 64 bits
- Para compilar: [.NET 10 SDK](https://dotnet.microsoft.com/download)

```powershell
winget install Microsoft.DotNet.SDK.10
```

## Rodar em modo de desenvolvimento

Abra `CapturaTela.slnx` no Visual Studio e aperte F5, ou:

```powershell
dotnet run --project CapturaTela/CapturaTela.csproj
```

## Gerar o instalador

Pré-requisito extra (uma vez só):

```powershell
winget install JRSoftware.InnoSetup
```

Depois, na raiz do repositório:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-installer.ps1
```

O instalador sai em `artifacts\installer\CapturaTela-Setup-<versão>.exe`.

- Já inclui o .NET: quem instalar não precisa instalar mais nada.
- Instala só para o usuário atual, sem pedir administrador.
- Cria atalho no Menu Iniciar (e, opcionalmente, na área de trabalho).
- Opção de iniciar junto com o Windows, direto na bandeja.
- Aparece em "Aplicativos instalados" para desinstalar.

### Nova versão

Aumente `<Version>` em `CapturaTela/CapturaTela.csproj` e gere o instalador de novo.
Instalar a versão nova por cima atualiza a anterior.
