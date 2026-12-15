# AITranscript

Aplicativo Windows para capturar microfone e áudio do sistema localmente, com
interface WPF e .NET 10. A **Fase 1** entrega o fluxo de gravação. Transcrição,
diarização, banco de dados, resumos e exportação pertencem ao roadmap.

## Executar

Requisitos: Windows com suporte ao .NET 10, SDK **10.0.302**, microfone e saída de
áudio habilitados. Habilite o acesso de aplicativos desktop ao microfone nas
configurações de privacidade do Windows. Não execute como administrador.

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
dotnet restore AITranscript.slnx
dotnet build AITranscript.slnx -c Release --no-restore
dotnet run --project src/AITranscript.Desktop -c Release --no-build --no-restore
```

O primeiro restore requer acesso ao nuget.org. Não ocorre dentro da aplicação.
Após restaurar as dependências, a aplicação não precisa de conexão com a rede.
Os arquivos de lock de dependências externas foram gerados e validados; consulte
[a validação](docs/validation.md). Use
`dotnet restore AITranscript.slnx --locked-mode` nas validações e mantenha os locks.

## Gravar

1. Selecione um microfone e a saída de áudio que deseja capturar.
2. Clique em **Iniciar gravação**. As duas origens são obrigatórias nesta fase.
3. Use **Pausar** para desligar a captura; **Retomar** abre novos arquivos.
4. Clique em **Encerrar** para finalizar e liberar os dispositivos.

Nenhuma gravação começa ao abrir o aplicativo, atualizar dispositivos ou após
um erro. O áudio do sistema inclui **todo** o som da saída selecionada. Use fones
para reduzir a recaptura acústica do sistema pelo microfone.

Os arquivos ficam em `%LOCALAPPDATA%/AITranscript/Recordings/<id-da-sessão>/`:

```text
session.json
0001-microphone.wav
0001-system.wav
0002-microphone.wav   # somente após retomar
0002-system.wav
```

Os formatos nativos de cada dispositivo são preservados. O manifesto registra
os horários UTC e os intervalos de cada segmento. Os WAVs não são misturados.
Fechar a janela aguarda a finalização da gravação antes de sair.

Os arquivos locais não são criptografados pela aplicação nesta fase. Não há
segredos, telemetria, analytics, uploads, clientes HTTP ou downloads de modelos.

## Validar

```powershell
dotnet restore AITranscript.slnx --locked-mode
dotnet build AITranscript.slnx -c Release --no-restore
dotnet test AITranscript.slnx -c Release --no-build --no-restore
dotnet format AITranscript.slnx --verify-no-changes --no-restore
dotnet list AITranscript.slnx package --vulnerable --include-transitive
```

Os testes automatizados usam dispositivos simulados e não gravam áudio.
O roteiro de hardware e as limitações conhecidas estão em
[docs/validation.md](docs/validation.md).

## Documentação

- [Regras do projeto](AGENTS.md)
- [Arquitetura e decisões técnicas](docs/architecture.md)
- [Roadmap incremental](docs/roadmap.md)
- [Validação e testes manuais](docs/validation.md)
- [Dependências e fontes consultadas](docs/dependencies.md)
