# AITranscript — instruções de engenharia

## Objetivo e escopo

Aplicativo Windows local para gravação explícita de microfone e áudio do sistema.
A Fase 1 entrega descoberta, captura WASAPI independente e controles de gravação.
A Fase 2 adiciona biblioteca local de sessões com SQLite/EF Core, importação dos
manifestos existentes, identificação de sessões incompletas e retenção manual.
Consulte `docs/architecture.md`, `docs/roadmap.md` e `docs/validation.md`.
Não adicionar transcrição, diarização, modelos ou exportação nesta fase.

## Convenções e arquitetura

- .NET 10, WPF, C#, identificadores em inglês; comunicação e documentação em pt-BR.
- Clean Architecture: Domain sem dependências externas; Application referencia
  Domain; Infrastructure implementa os contratos de Application; Desktop compõe
  dependências e apresenta a interface usando MVVM e CommunityToolkit.Mvvm.
- Injeção por construtor. Resolver serviços somente no ponto de composição.
- Code-behind apenas para ciclo de vida da janela e interação visual.
- KISS, DRY e YAGNI (Ponytail): sem mediadores, repositórios genéricos, barramentos,
  plugins ou abstrações para funcionalidades futuras.
- Operações de áudio/disco fora da thread da interface. Filas limitadas; nunca
  descartar buffers silenciosamente. Encerrar e informar erros de captura.
- Serializar transições de gravação. Parar deve aguardar buffers e finalizar WAVs.
- Cada origem possui dispositivo, captura, fila e arquivo próprios.
- Pausar libera os dispositivos. Retomar cria outro par de segmentos; registrar
  timestamps em UTC. Nunca concatenar cabeçalhos WAV ou misturar as origens.

## Segurança e privacidade

- Local-first e offline-first. Sem telemetria, analytics ou upload.
- Iniciar somente por ação explícita na interface. Inicialização, descoberta,
  reconexão e recuperação de erro nunca iniciam gravações.
- Nenhuma requisição externa durante captura ou transcrição. Não adicionar
  verificações de atualização, downloads de modelo ou clientes HTTP nesse fluxo.
- Não solicitar privilégios administrativos; manifesto `asInvoker`.
- Salvar em `%LOCALAPPDATA%/AITranscript/Recordings`, sem exigir escrita em
  Program Files. Não registrar áudio, transcrições ou IDs de dispositivos em logs.
- Não armazenar segredos em texto simples. Caso uma fase futura precise deles,
  usar Windows Credential Manager ou DPAPI no escopo do usuário.
- WAVs e manifestos são dados sensíveis locais, não criptografados nesta fase;
  não afirmar que o diretório oferece criptografia ou isolamento de outros
  processos executados pela mesma conta. Não versionar gravações ou segredos.
- Preservar arquivos parciais em falhas e indicar sessão incompleta. Nunca
  retomar automaticamente após falhas ou reinício.
- Biblioteca: preservar manifestos originais na importação; validar GUIDs e nomes
  de arquivos; não seguir links/reparse points de pastas de sessão. Confirmar
  remoção e exclusão definitiva; nunca aplicar expiração automática.
- Migrar o catálogo somente com backup quando já existir banco. Nunca usar
  EnsureCreated junto às migrações. Áudio permanece fora do SQLite.

## Dependências

- Consultar Context7 antes de usar APIs externas; se indisponível, consultar
  documentação oficial da versão exata e registrar a fonte.
- Usar versões estáveis exatas (`[x.y.z]`) e manter `packages.lock.json` de todos
  os projetos. Fonte única: nuget.org. Revisar transitivas, licenças e auditoria.
- Atualizações são decisões explícitas: atualizar versão, restaurar locks,
  executar auditoria e testes; não usar versões flutuantes ou previews.
- Dependências de fases futuras só entram quando a funcionalidade começar.
- Restore/auditoria podem usar rede em desenvolvimento, fora da aplicação.
  Para CLI local: `$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'`.

## Fluxo de desenvolvimento

1. Ler estas instruções e os documentos; inspecionar os pontos afetados.
2. Escolher a menor alteração que resolve o requisito e respeita as camadas.
3. Para comportamento não trivial, testar a interface pública com dispositivos
   simulados; usar armazenamento real em diretório temporário quando aplicável.
4. Não acessar microfone nem iniciar captura em testes automatizados. Testes de
   hardware são manuais e dependem de ação explícita do usuário.
5. Executar restore bloqueado, build Release, testes, formatação e auditoria:

   ```powershell
   dotnet restore AITranscript.slnx --locked-mode
   dotnet build AITranscript.slnx -c Release --no-restore
   dotnet test AITranscript.slnx -c Release --no-build --no-restore
   dotnet format AITranscript.slnx --verify-no-changes --no-restore
   dotnet list AITranscript.slnx package --vulnerable --include-transitive
   ```

6. Revisar falhas, concorrência, descarte de recursos, integridade e privacidade.
7. Reportar resultados reais e limitações. Não desabilitar testes ou avisos.

## Git

- Preservar alterações existentes; não fazer mudanças alheias ao escopo.
- Para novas entregas, criar branch a partir de main atualizada e abrir PR,
  conforme autorização do usuário. Commit/push pertencem a esse fluxo autorizado;
  não fazer merge automaticamente. Usar Conventional Commit.
- Antes de excluir uma branch remota correspondente a uma branch local,
  solicitar confirmação explícita.
