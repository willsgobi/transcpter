# Biblioteca local de sessões — Fase 2

## Persistência e compatibilidade

`SqliteRecordingStore` implementa os contratos específicos `IRecordingStore` e
`IRecordingLibrary`. `RecordingController` continua conhecendo somente o primeiro.
Não há repositório genérico, serviço de rede ou dependência EF Core nas camadas
Domain/Application. `JsonRecordingStore` continua produzindo os manifestos da
Fase 1 e permanece coberto pelos testes anteriores.

```text
ação explícita de gravar
  RecordingController
    SqliteRecordingStore.SaveAsync
      session.json (formato da Fase 1)
      library.db (metadados e snapshot JSON)

abrir a janela
  inicializar biblioteca e migração
  importar/reconciliar manifestos existentes
  descobrir dispositivos, sem capturar
```

O catálogo contém GUID, tempos em ticks UTC, falha, quantidade de segmentos,
estado de lixeira e snapshot do manifesto. Os ticks permitem ordenação no SQLite
sem comparações SQL de DateTimeOffset. Os WAVs permanecem em arquivos separados.

Manifestos são escritos antes do catálogo. Se houver interrupção entre as duas
gravações, a próxima inicialização reconcilia o catálogo com os manifestos. Isso
não é uma transação distribuída entre disco e SQLite. Uma exclusão parcial que
falhe mantém o registro na lixeira para nova tentativa.

Cada operação usa um DbContext próprio e é serializada. O trabalho roda fora da
thread WPF, inclusive as operações SQLite que são síncronas internamente.
Um arquivo `.library.lock`, aberto sem compartilhamento durante a vida do
catálogo, impede outra instância de importar, mover ou apagar uma gravação ativa.
O sistema operacional libera esse bloqueio se o processo terminar.

## Migração e backup

`20261215000100_InitialSessionLibrary` cria somente a tabela Sessions e seu índice.
A migração tem Down que remove apenas essa tabela; nunca remove WAVs ou JSONs.
Seu modelo congelado é independente da configuração do modelo em runtime.

A inicialização usa MigrateAsync, sem EnsureCreated. Se o banco já existir e
houver migrações pendentes, cria primeiro uma cópia consistente com
SqliteConnection.BackupDatabase em `.backups/library-<UTC>-<GUID>.db`. Falha no
backup impede a migração. A primeira criação de um banco novo dispensa backup.

Para recuperar um catálogo: feche todas as instâncias, preserve uma cópia do banco
atual e substitua `library.db` pelo backup escolhido. Não faça isso com gravação
ou conexão SQLite ativa. Abra novamente; os manifestos reconciliam as sessões.
Não copie apenas o arquivo principal de um banco em uso: o journal/WAL pode conter
dados ainda não refletidos nele. Não remova automaticamente locks de migração do
EF Core; investigue uma migração interrompida com a aplicação fechada.

## Importação e sessões interrompidas

Somente pastas de primeiro nível com GUID no formato N são importadas, incluindo
as pastas da lixeira. O GUID do manifesto deve corresponder ao diretório. A
importação é idempotente, preserva os bytes dos manifestos e não abre áudio.

São recusados manifestos maiores que 16 MiB, JSON inválido, identidades ausentes,
sequências inválidas, nomes duplicados, caminhos absolutos, separadores de
diretório, alternate data streams e nomes que não sejam WAV. Links/reparse points
e subpastas inesperadas de sessão também são recusados. Pastas conflitantes com
o mesmo GUID na biblioteca e lixeira são preservadas, sem escolher uma cópia.
O resultado informa quantas sessões foram importadas e quantos manifestos foram
ignorados, sem expor conteúdo sensível em logs.

StoppedAt nulo significa sessão interrompida após reabertura da aplicação. Uma
falha ou a ausência de qualquer WAV também aparece como incompletude nos detalhes.
Os arquivos parciais permanecem intactos. Esta fase detecta e disponibiliza dados
para inspeção; não repara cabeçalhos WAV nem retoma gravação automaticamente.

## Retenção e exclusão

- Não há prazo automático, coleta em background ou limpeza por tamanho.
- Mover para a lixeira requer confirmação; move a pasta inteira para `.trash/<id>`.
- Restaurar move a pasta de volta, sem sobrescrever uma pasta existente.
- Excluir definitivamente requer outra confirmação, disponível somente na lixeira.
  Remove os arquivos daquela pasta verificada e depois sua entrada no catálogo.
- Pastas com links ou subpastas inesperadas não são apagadas recursivamente.
- Alterar a sessão ativa é proibido no armazenamento. A interface bloqueia a
  gestão da biblioteca enquanto uma sessão estiver gravando ou pausada.
- Uma interrupção entre movimento e atualização SQL é reconciliada pela posição
  do manifesto na próxima inicialização. Falha SQL durante um movimento tenta
  devolver a pasta à posição anterior.

Excluir não é apagamento forense: backups do catálogo podem conter metadados,
e SQLite, sistema de arquivos e backups do Windows podem manter resíduos. Os
backups são mantidos manualmente, sem expiração, e não contêm os WAVs.
Não há criptografia adicionada nesta fase. Não são armazenados segredos.

## Interface e verificação

A aba Biblioteca lista sessões, abre seus detalhes, identifica WAVs ausentes e
oferece lixeira/restauração. Abrir sessão não significa reproduzir áudio ou gravar.
Se a inicialização falhar, a aba é selecionada para mostrar o erro e a gravação
permanece indisponível até uma inicialização bem-sucedida.

Os testes usam SQLite real em diretório temporário para persistência, ordenação,
importação, segurança de caminhos, retenção, backup, migração, exclusividade e
reconciliação após movimento interrompido. Os testes da ViewModel usam o contrato
de armazenamento e uma captura proibida para verificar que consultar ou restaurar
sessões não aciona hardware. A suíte completa de 39 casos passou na execução do
agente, junto com restore bloqueado, build Release, formatação e auditoria
transitiva. A homologação visual e de hardware permanece pendente. Consulte
[validation.md](validation.md).
