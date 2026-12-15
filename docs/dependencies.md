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
| Microsoft.NET.Test.Sdk | 18.0.1 | Execução de testes | MIT |
| xunit.v3 | 3.2.2 | Testes de comportamento | Apache-2.0 |
| xunit.runner.visualstudio | 3.1.5 | Adapter de testes | Apache-2.0 |

Fontes consultadas:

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
dependências não utilizadas. Não há pacotes Whisper, EF/SQLite, Pyannote, Ollama,
Open XML ou QuestPDF instalados nesta fase.

O restore inicial foi bloqueado no ambiente (`NU1301`). Após o usuário restaurar
os pacotes fora desse ambiente, os cinco projetos passaram pelo restore com
`--locked-mode`, o build Release completo e os 20 testes. Os locks gerados pelo
NuGet registram as versões resolvidas e os hashes das dependências externas.
Mantenha esses arquivos no controle de versão. Isso não substitui a auditoria de
vulnerabilidades ou uma verificação independente dos binários; consulte o estado
dessas verificações em [validation.md](validation.md).
