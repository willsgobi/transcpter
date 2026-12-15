# Dependências verificadas

Consulta inicial em 14/12/2026. Os números abaixo são versões estáveis escolhidas
e fixadas com intervalo exato; não representam uma promessa de serem as últimas
versões disponíveis. Atualizações exigem revisão explícita.

| Dependência | Versão | Uso | Licença declarada |
| --- | --- | --- | --- |
| SDK .NET | 10.0.302 | Build e WPF; instalado no ambiente | MIT / componentes conforme distribuição |
| NAudio.Wasapi | 2.2.1 | Captura e enumeração WASAPI; traz NAudio.Core | MIT |
| CommunityToolkit.Mvvm | 8.4.0 | ObservableObject e AsyncRelayCommand | MIT |
| Microsoft.Extensions.DependencyInjection | 10.0.0 | Composição e lifetimes | MIT |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.0 | Catálogo SQLite da Fase 2, incluindo driver e runtime SQLite transitivos | MIT; bindings SQLitePCLRaw Apache-2.0; SQLite em domínio público |
| SQLitePCLRaw.lib.e_sqlite3 | 3.53.3 | Override nativo explícito: evita o SQLite vulnerável trazido pela transitiva 2.1.11 | LICENSE.txt do pacote declara SQLite em domínio público |
| Microsoft.NET.Test.Sdk | 18.0.1 | Execução de testes | MIT |
| xunit.v3 | 3.2.2 | Testes de comportamento | Apache-2.0 |
| xunit.runner.visualstudio | 3.1.5 | Adapter de testes | Apache-2.0 |

Fontes consultadas:

- [EF Core SQLite 10.0.0 no NuGet](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.0)
- [SQLite nativo 3.53.3 no NuGet](https://www.nuget.org/packages/SQLitePCLRaw.lib.e_sqlite3/3.53.3)
- [Aviso GHSA-2m69-gcr7-jv3q / CVE-2025-6965](https://github.com/advisories/GHSA-2m69-gcr7-jv3q)
- [Limitações SQLite, incluindo DateTimeOffset](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations)
- [Migrações EF Core](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/managing)
- [Backup online SQLite](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup)

- [NAudio.Wasapi 2.2.1 no NuGet](https://www.nuget.org/packages/NAudio.Wasapi/2.2.1)
- [Guia loopback na tag v2.2.1](https://github.com/naudio/NAudio/blob/v2.2.1/Docs/WasapiLoopbackCapture.md)
- [WasapiCapture v2.2.1: construção e eventos](https://github.com/naudio/NAudio/blob/v2.2.1/NAudio.Wasapi/WasapiCapture.cs)
- [WaveFileWriter v2.2.1: finalização e limites](https://github.com/naudio/NAudio/blob/v2.2.1/NAudio.Core/Wave/WaveOutputs/WaveFileWriter.cs)
- [MVVM Toolkit 8.4.0 no NuGet](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.0)
- [ObservableObject](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/observableobject)
- [AsyncRelayCommand](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/asyncrelaycommand)
- [DI 10.0.0 no NuGet](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection/10.0.0)
- [Uso de DI](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/usage)
- [Configuração do SDK Desktop/WPF](https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props-desktop)
- [xUnit v3](https://xunit.net/docs/getting-started/v3/getting-started)
- [xunit.v3 3.2.2](https://www.nuget.org/packages/xunit.v3/3.2.2)
- [xUnit1051: cancelamento de operações em testes](https://xunit.net/xunit.analyzers/rules/xUnit1051)
- [Adapter 3.1.5](https://www.nuget.org/packages/xunit.runner.visualstudio/3.1.5)
- [Test SDK 18.0.1](https://www.nuget.org/packages/Microsoft.NET.Test.Sdk/18.0.1)

Context7 retornou documentação do NAudio na tag 2.2.1. A consulta do Toolkit
8.4.0 não retornou trechos; foram consultados o NuGet da versão exata e os guias
oficiais. A documentação .NET foi servida sem índice específico da versão 10;
o SDK instalado e o build das camadas centrais confirmam o target net10.0.

O projeto usa o pacote específico WASAPI, evitando o metapacote NAudio e suas
dependências não utilizadas. Não há pacotes Whisper, Pyannote, Ollama,
Open XML ou QuestPDF instalados nesta fase.

O restore inicial foi bloqueado no ambiente (`NU1301`). Após o usuário restaurar
os pacotes fora desse ambiente, os cinco projetos passaram pelo restore com
`--locked-mode`, o build Release completo e os 20 testes. Os locks gerados pelo
NuGet registram as versões resolvidas e os hashes das dependências externas.
Mantenha esses arquivos no controle de versão. Isso não substitui a auditoria de
vulnerabilidades ou uma verificação independente dos binários; consulte o estado
dessas verificações em [validation.md](validation.md). Esses resultados completos
referem-se à Fase 1. Na Fase 2, a documentação EF Core foi consultada via Context7
(índice atual, sem versão 10 específica) e nas fontes oficiais acima. O pacote
10.0.0 foi fixado, mas seu download inicial foi bloqueado com NU1301 no agente.
O usuário executou o restore fora desse ambiente e atualizou os locks transitivos.
O restore executado pelo usuário identificou NU1903 na transitiva nativa 2.1.11.
Foi adicionada referência exata a SQLitePCLRaw.lib.e_sqlite3 3.53.3, que publica
SQLite acima do mínimo 3.50.2 recomendado pelo aviso. A auditoria permanece
habilitada. Na validação final de 14/12/2026, o agente executou restore bloqueado,
build Release sem avisos, 39 testes aprovados e formatação da solução. A auditoria
direta e transitiva pela fonte nuget.org não identificou pacotes vulneráveis nos
cinco projetos. O teste de migração confirmou SQLite nativo 3.53.3 em execução.

As licenças das dependências adicionadas foram revisadas nos arquivos `.nuspec`
dos pacotes restaurados: EF Core, Microsoft.Data.Sqlite.Core e Microsoft.Extensions
declaram MIT; SQLitePCLRaw.bundle_e_sqlite3, core e provider.e_sqlite3 2.1.11
declaram Apache-2.0. O `LICENSE.txt` de SQLitePCLRaw.lib.e_sqlite3 3.53.3 declara
SQLite em domínio público. Os locks registram versões e hashes; não foi realizada
uma auditoria independente do código dos binários nativos. Consulte os resultados
e as pendências de homologação em [validation.md](validation.md).
