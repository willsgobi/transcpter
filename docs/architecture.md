# Arquitetura técnica

## Escopo implementado

A Fase 1 é a base de gravação Windows. A Fase 2 adiciona catálogo SQLite/EF Core,
importação, abertura e retenção manual de sessões. Não há inferência. As decisões
de persistência, backup e recuperação estão em [session-library.md](session-library.md).

## Projetos e dependências

```mermaid
flowchart LR
    Desktop[Desktop · WPF / MVVM / composição] --> Application
    Desktop --> Infrastructure
    Infrastructure[Infrastructure · WASAPI / arquivos locais] --> Application
    Application[Application · coordenação e contratos] --> Domain
    Domain[Domain · sessão / segmentos / dispositivos / estados]
    Tests[Testes · capturas simuladas] --> Desktop
```

| Projeto | Responsabilidade |
| --- | --- |
| AITranscript.Domain | Dados de sessão, segmentos, dispositivos, origens e estados; sem pacotes externos |
| AITranscript.Application | RecordingController, transições serializadas, coordenação das duas origens; contratos de captura, descoberta e armazenamento |
| AITranscript.Infrastructure | WASAPI, WAVs, manifestos JSON e catálogo EF Core/SQLite com migração e backup |
| AITranscript.Desktop | WPF, MainViewModel e SessionLibraryViewModel, controles, biblioteca e composição DI |
| AITranscript.Tests | Contratos de gravação com hardware simulado, manifesto real temporário e comportamento da ViewModel |

As referências apontam para dentro. WPF e NAudio não aparecem no Domain ou
Application. Não há camada de apresentação duplicada, service locator, mediador
ou repositório genérico. Os contratos isolam efeitos reais de hardware e disco.

## Composição e ciclo de vida

`App.OnStartup` registra os serviços com Microsoft.Extensions.DependencyInjection
e valida o grafo. `MainViewModel` e `RecordingController` são únicos por processo.
Cada segmento recebe **duas novas instâncias** de captura pelo factory.

Abrir a janela apenas enumera dispositivos ativos. Enumerar endpoints de captura
e renderização não inicia fluxos. A criação e o início dos dispositivos ocorrem
exclusivamente depois do comando explícito de iniciar/retomar.

Fechar a janela desabilita os controles, aguarda o controlador liberar as
capturas e finalizar o manifesto, e então permite o encerramento do processo.

## Fluxo de áudio

```mermaid
flowchart LR
    Mic[Endpoint de captura] --> WC[WasapiCapture]
    WC --> MQ[Fila limitada · microfone]
    MQ --> MW[Writer em background]
    MW --> MF[microphone.wav]
    Render[Endpoint de renderização] --> LC[WasapiLoopbackCapture]
    LC --> SQ[Fila limitada · sistema]
    SQ --> SW[Writer em background]
    SW --> SF[system.wav]
```

Os dispositivos são selecionados por ID, reabertos explicitamente e validados
quanto ao tipo e estado. A captura usa o formato nativo de cada endpoint; não
há resampling, codificação comprimida, mistura ou inferência nesta fase.

NAudio 2.2.1 captura o SynchronizationContext no construtor. As instâncias são
criadas em background para que eventos de áudio não dependam da thread WPF.
O callback copia somente os bytes válidos, pois o buffer nativo é reutilizado.
Cada origem tem uma fila com capacidade de 64 pacotes e um consumidor próprio.
Escrita em disco e preenchimento de silêncio ocorrem fora do callback.

Fila cheia, desconexão, falha de escrita e limite de WAV tornam a sessão
incompleta e encerram ambas as origens. Não há descarte silencioso de buffers
nem reconexão automática. Parar aguarda o evento nativo, o consumo da fila e a
finalização dos cabeçalhos WAV. Os arquivos existentes nunca são sobrescritos.

## Estados e pausa

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Recording: Iniciar explicitamente
    Recording --> Paused: Pausar / finalizar par
    Paused --> Recording: Retomar / novo par
    Recording --> Idle: Encerrar / finalizar sessão
    Paused --> Idle: Encerrar sessão
    Recording --> Faulted: Falha / parar ambas
    Paused --> Faulted: Falha ao retomar ou salvar
    Idle --> Faulted: Falha ao iniciar
    Faulted --> Recording: Nova ação explícita / nova sessão
```

O controlador protege as transições com SemaphoreSlim. Comandos inválidos não
alteram a sessão ativa. Cliques concorrentes não criam pares duplicados. Após
falha de uma origem, a outra é encerrada mesmo que sua finalização também falhe.

Pausar realmente encerra os fluxos e libera os dispositivos. Retomar cria o par
`0002`, `0003` etc. na mesma pasta, mantendo a seleção original. Para trocar os
dispositivos, encerre a sessão e comece outra. O intervalo de pausa fica fora dos
WAVs e é identificado pelos timestamps dos segmentos no manifesto.

## Armazenamento e tempo

Uma sessão recebe um GUID gerado internamente. O caminho é derivado desse GUID,
sem nomes informados pelo usuário. Um manifesto é salvo antes de abrir os
dispositivos e atualizado nas transições com arquivo temporário e substituição
no mesmo diretório. Ele inclui IDs locais dos dispositivos, horários UTC, nomes
relativos dos WAVs e indicação de falha. Esses metadados também são sensíveis.

O loopback não entrega callbacks quando não há reprodução. A implementação
preenche lacunas com silêncio e completa o trecho final usando tempo monotônico.
Isso mantém uma duração **aproximada**, inclusive para saídas silenciosas.
O início das duas origens e o alinhamento entre elas **não são sample-accurate**:
timestamps de callback incluem latência do driver e agendamento. Calibração e
relógios dos dispositivos precisam de medição antes de prometer precisão para
diarização ou gravações longas. Não atribuir locutores com base apenas na origem.

Cada arquivo WAV é limitado a 4.000.000.000 bytes de dados, abaixo do limite
RIFF. A aplicação informa falha ao atingir esse limite; não há rollover
automático. Em 48 kHz, estéreo float32, isso corresponde a cerca de 2,9 horas
por segmento. Pausar/retomar permite começar outro segmento explicitamente.

Uma queda do processo pode deixar WAVs com cabeçalhos incompletos e manifesto
com `StoppedAt` nulo. Os arquivos permanecem no disco; reparo automático e
recuperação de sessões não são funcionalidades da Fase 1.

## Privacidade e segurança

- A aplicação não possui cliente de rede, telemetria ou inicialização de captura
  em background. A restrição de rede é por construção do fluxo atual.
- Restore e auditoria de pacotes são tarefas de desenvolvimento e podem acessar
  nuget.org antes de executar o produto. Nunca rodá-las durante gravação.
- Privilégios do usuário atual (`asInvoker`), sem instalador elevado ou serviço.
- Dados em LocalApplicationData, sem segredos e sem logs de conteúdo sensível.
- Não há criptografia própria de áudio nesta fase. O diretório herda as
  permissões do perfil Windows; processos da mesma conta podem acessá-lo.
- A aplicação não altera configurações de microfone do Windows nem o firewall.
  Restrições de dispositivo são apresentadas como erro ao usuário.

## Decisões

| Decisão | Motivo e consequência |
| --- | --- |
| Par de WAVs por segmento | Separação das origens e pausa real sem concatenar WAVs |
| JSON local na Fase 1 | Persistir integridade e tempos sem antecipar o domínio de banco |
| NAudio.Wasapi 2.2.1 | APIs estáveis verificadas na documentação da tag exata; pacote específico evita MIDI/WinForms desnecessários |
| ServiceCollection sem Generic Host | Composição suficiente para uma janela; sem adicionar serviços de configuração/logging não usados |
| Falha de uma origem encerra ambas | Evita apresentar sessão parcialmente capturada como completa |
| Testes sem hardware | Repetibilidade e proibição de gravação automática |

A validação completa e os testes de hardware permanecem condições para aceitar
a fase; ver [validation.md](validation.md). Dependências de inferência e exportação
só serão adicionadas quando suas fases forem iniciadas.
