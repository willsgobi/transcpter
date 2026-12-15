# Validação do AITranscript

## Entrega atual — Fase 2

Validação executada pelo agente em 14/12/2026, em Windows x64, SDK .NET
10.0.302 e runtime .NET 10.0.10. Nenhum dispositivo ou fluxo de áudio foi aberto.

Branch: `feat/phase-2-session-library`, criada a partir de `main` no commit
`83e6dc57286952ae3bb0e4c273dce3650ab80312`, também observado em `origin/main`.
As referências remotas foram atualizadas antes da publicação.

| Verificação da Fase 2 | Resultado observado |
| --- | --- |
| Revisão de fluxo e segurança | Migração com backup, importação preservando JSON/WAV, paths limitados a GUID/nomes simples, lixeira/restauração e bloqueio de sessão ativa implementados |
| Restore bloqueado | Aprovado nos cinco projetos com `dotnet restore AITranscript.slnx --locked-mode` |
| Build Release | Aprovado nos cinco projetos, zero avisos e zero erros |
| Testes xUnit | 39 aprovados, zero falhas e zero ignorados; duração reportada de 2 s. Incluem 15 casos SQLite real e 4 casos de ViewModel da Fase 2, sem acesso a hardware |
| Formatação e análise da solução | `dotnet format AITranscript.slnx --verify-no-changes --no-restore` aprovado |
| Auditoria transitiva | Nenhum pacote vulnerável identificado nos cinco projetos pela fonte nuget.org. Mantido override exato SQLitePCLRaw.lib.e_sqlite3 3.53.3; teste confirmou a versão nativa carregada |
| Licenças das novas dependências | Metadados dos pacotes restaurados revisados: Microsoft MIT, bindings SQLitePCLRaw Apache-2.0 e SQLite nativo em domínio público; detalhes em dependencies.md |
| Git diff --check | Aprovado; apenas aviso de conversão LF/CRLF pelo Git |
| Verificação visual/hardware | Não realizada; nenhum áudio real capturado |

Os resultados da Fase 1 abaixo são históricos. Os bloqueios anteriores de execução,
formatação e auditoria foram resolvidos nesta execução com autorização para operar
fora do sandbox. A validação automatizada da Fase 2 está concluída; a homologação
visual e de hardware continua pendente e não é substituída pelos testes simulados.

Roteiro adicional de aceitação:

1. Preservar uma cópia de sessões de teste da Fase 1; abrir a biblioteca e conferir
   importação idempotente, ordem por horário e bytes dos WAVs/manifestos inalterados.
2. Abrir uma sessão sem StoppedAt e outra com WAV ausente; verificar aviso de
   incompletude, sem reparo de arquivos ou captura automática.
3. Solicitar exclusão e cancelar; nada deve mudar. Confirmar mover para lixeira,
   reiniciar o aplicativo e restaurar; os dois WAVs devem conservar seus bytes.
4. Na lixeira, confirmar exclusão definitiva de uma sessão de teste. As outras
   sessões permanecem intactas. Backups do catálogo podem manter metadados.
5. Tentar gerir a biblioteca enquanto grava ou pausa; os comandos ficam
   indisponíveis. Uma segunda instância não deve adquirir o mesmo catálogo.
6. Usar banco de teste existente, conferir backup antes da migração e as
   migrações aplicadas. Nunca testar exclusão definitiva sobre dados privados.

## Histórico — Fase 1

## Resultados desta execução

Ambiente: Windows x64, SDK .NET 10.0.302, runtime .NET 10.0.10.
Nenhum microfone ou fluxo de áudio do sistema foi aberto durante a validação.

| Verificação | Resultado observado |
| --- | --- |
| Solução e projetos | AITranscript.slnx criado com os cinco projetos |
| Build Release Domain e Application | Aprovado, zero avisos e zero erros |
| Checagens executáveis do núcleo | 8 aprovadas, com capturas simuladas e armazenamento JSON real |
| XML de projetos, XAML e manifestos | 11 arquivos sintaticamente válidos |
| Formatação de whitespace por diretório | Aprovada com --verify-no-changes |
| Restore de pacotes externos | Aprovado com --locked-mode após o restore executado pelo usuário |
| Build Release da solução completa | Aprovado nos cinco projetos, zero avisos e zero erros |
| Testes xUnit | 20 aprovados, zero falhas e zero ignorados; duração de 251 ms |
| Formatação com análise da solução | Bloqueada: acesso negado ao named pipe do build host Roslyn/MSBuild |
| Auditoria de vulnerabilidades | Bloqueada: conexão à fonte de auditoria recusada pelo ambiente (127.0.0.1:9); sem conclusão sobre vulnerabilidades |
| Execução visual e hardware real | Não realizada |

As oito checagens adicionais exercitaram inicialização sem captura; ciclo de
gravação com separação, pausa e retomada; transições inválidas; falha parcial
ao iniciar; falha durante captura; falha de armazenamento; encerramento; e
substituição real do manifesto. O runner temporário está em
`artifacts/core-checks`, fora da solução e ignorado pelo Git. Ele usa os arquivos
reais de Application/Domain e JsonRecordingStore, sem substituir dependências
por implementações falsas. Os dispositivos de áudio são simulados. Esse runner
não substitui a execução da suíte xUnit nem valida WASAPI real.

Após o usuário restaurar os pacotes fora do ambiente restrito, o build identificou
duas ocorrências de xUnit1051. As chamadas a File.ReadAllTextAsync e Task.WaitAsync
nos testes passaram a receber TestContext.Current.CancellationToken. A solução
completa e os 20 testes foram então validados neste ambiente, mantendo os avisos
como erros. Os cinco projetos agora possuem locks gerados pelo NuGet.

**A Fase 1 ainda não está homologada em hardware real.** Permanecem pendentes
a execução visual, os testes manuais de captura e as verificações bloqueadas
registradas na tabela.

## Testes automatizados mantidos

- Controlador: inicialização passiva, origens e arquivos separados, pausa real,
  retomada, parada nos dois estados, drenagem antes de retornar a Idle, falhas,
  transições inválidas, início concorrente, nova sessão e encerramento.
- Armazenamento: JSON real em diretório temporário, atualização do manifesto,
  nomes separados e caminhos derivados exclusivamente de GUID.
- ViewModel: descoberta sem captura, dispositivos ausentes e mensagens de erro
  sem detalhes técnicos sensíveis.
- Captura: escrita WAV com IWaveIn simulado, cópia do buffer nativo reutilizado,
  respeito a BytesRecorded, finalização do cabeçalho e silêncio no loopback.

## Reexecutar em ambiente com NuGet permitido

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
dotnet restore AITranscript.slnx
# Revisar e manter os packages.lock.json gerados, inclusive transitivas.
dotnet restore AITranscript.slnx --locked-mode
dotnet build AITranscript.slnx -c Release --no-restore
dotnet test AITranscript.slnx -c Release --no-build --no-restore
dotnet format AITranscript.slnx --verify-no-changes --no-restore
dotnet list AITranscript.slnx package --vulnerable --include-transitive --no-restore
```

Se o ambiente não permitir servidores de build/named pipes, o build das camadas
centrais foi possível com a configuração local abaixo. Ela não altera o produto
nem libera rede; a análise da solução pelo dotnet format ainda usa seu build host.

```powershell
$env:DOTNET_CLI_USE_MSBUILD_SERVER='false'
dotnet build src/AITranscript.Application -c Release --no-restore `
  --disable-build-servers -p:UseSharedCompilation=false -m:1 --tl:off
dotnet format whitespace . --folder --exclude artifacts --verify-no-changes
```

## Roteiro manual — iniciar somente pela interface

Executar como usuário comum, sem gravação/transcrição de dados privados no teste.
Os procedimentos abaixo exigem ação explícita do operador e não foram executados
automaticamente.

| Caso | Ação e resultado esperado |
| --- | --- |
| Inicialização | Abrir o aplicativo e atualizar dispositivos; estado Idle, nenhum indicador de captura do Windows e nenhum WAV criado |
| Sem dispositivo | Desabilitar/conectar endpoints antes de iniciar; lista reflete a descoberta e iniciar fica desabilitado se faltar alguma origem |
| Seleção explícita | Escolher dispositivos que não sejam os padrões; verificar que são os endpoints efetivamente capturados |
| Duas origens | Usar fones, falar e reproduzir um tom local; iniciar e encerrar; confirmar WAVs diferentes, formato nativo e conteúdo correspondente |
| Silêncio do sistema | Gravar sem reprodução, depois reproduzir áudio local; verificar que o WAV não comprime o período inicial silencioso |
| Pausa | Pausar, falar/reproduzir áudio e retomar; não deve haver captura durante a pausa; novo par com numeração sequencial na mesma sessão |
| Parada pausada | Encerrar enquanto pausado; manifesto recebe StoppedAt sem abrir novos dispositivos |
| Troca de origem | Encerrar, trocar seleções e iniciar; nova pasta de sessão, sem sobrescrever a anterior |
| Desconexão | Desconectar um endpoint durante captura; ambas as origens param, interface informa falha e arquivos parciais permanecem |
| Permissão negada | Negar microfone para apps desktop; erro tratado, nenhuma origem permanece ativa e não há pedido de elevação |
| Fechamento | Fechar a janela gravando; aguardar finalização, reproduzir WAVs e verificar ausência de processo/dispositivo ativo |
| Concorrência | Clicar rapidamente nos controles; nenhum par duplicado ou WAV sobrescrito |
| Disco cheio/inacessível | Usar ambiente de teste com quota/diretório bloqueado; ambas as origens param e a interface informa falha de persistência |
| Offline | Desconectar rede antes de abrir; gravar/pausar/retomar/parar funciona; nenhum download, prompt de login ou fallback externo |
| Rede durante captura | Observar tráfego do processo com ferramenta local; não deve haver requisições externas |
| Teclado e DPI | Navegar por Tab e teclas de acesso, testar foco, contraste e escalas 100%, 150% e 200%; seletores e controles permanecem utilizáveis |
| Duração/alinhamento | Gravar marcadores sonoros conhecidos, comparar inícios, silêncios e drift; registrar latência por equipamento antes de prometer precisão |

## Limitações conhecidas

- Alinhamento entre origens é aproximado, baseado em callbacks e relógio
  monotônico. Não há sincronização por amostra ou correção de drift.
- Loopback captura todo o áudio da saída selecionada, incluindo notificações.
- Cada WAV tem limite de 4.000.000.000 bytes de dados; ao atingir o limite, a
  sessão é encerrada como incompleta. Não existe rollover automático.
- Queda forçada do processo pode deixar cabeçalhos WAV incompletos. Preservação
  do arquivo não implica recuperabilidade garantida; reparo pertence a outra fase.
- Arquivos locais não são criptografados pela aplicação. Não existem segredos
  armazenados. A Fase 2 adiciona biblioteca e retenção manual, sem expiração.
- A homologação visual e de hardware permanece pendente. Formatação e auditoria
  foram aprovadas na validação automatizada da Fase 2 registrada acima.
