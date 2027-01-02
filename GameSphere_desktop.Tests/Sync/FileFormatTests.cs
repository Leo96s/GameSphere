using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The files as version 0.2.0 wrote them: they are read, and written again byte by byte.</summary>
public sealed class FileFormatTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();

    [Fact]
    public void The_state_is_read_and_written_as_before()
    {
        Put("state.json", StateFile);

        new LocalState(_data.Folder, _log).Save();

        Same(StateFile, "state.json");
    }

    [Fact]
    public void The_queue_is_read_and_written_as_before()
    {
        Put("outbox.json", OutboxFile);

        // Writes the queue again, though nothing is held.
        new Outbox(_data.Folder, _log).DropHeld();

        Same(OutboxFile, "outbox.json");
    }

    [Fact]
    public void The_index_of_the_copies_is_read_and_written_as_before()
    {
        Put("copies.json", CopiesFile);
        // Internal to the app.
        var type = typeof(LocalState).Assembly.GetType("GameSphere_desktop.Copies.CopyIndex")!;

        type.GetMethod("Save")!.Invoke(Activator.CreateInstance(type, _data.Folder, _log), null);

        Same(CopiesFile, "copies.json");
    }

    [Fact]
    public void What_was_kept_of_the_library_is_read_and_written_as_before()
    {
        Put("library-cache/library.json", LibraryFile);
        Put("library-cache/game-7.json", GamePageFile);
        var cache = new LibraryCache(_data.Folder, _log);
        var library = Assert.IsType<LibrarySnapshot>(cache.Load());
        var page = Assert.IsType<GameSnapshot>(cache.LoadGame(7));

        cache.Save(library, cache.Generation);
        cache.SaveGame(page, cache.Generation);

        Same(LibraryFile, "library-cache/library.json");
        Same(GamePageFile, "library-cache/game-7.json");
    }

    public void Dispose() => _data.Dispose();

    private void Put(string name, string text)
    {
        var path = _data.Folder.FilePath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private void Same(string expected, string name)
    {
        // Indented files have the line ends of the system.
        Assert.Equal(expected.ReplaceLineEndings("\n"), File.ReadAllText(_data.Folder.FilePath(name)).ReplaceLineEndings("\n"));
        Assert.Empty(_log.Entries);
    }

    private const string StateFile = """
{
  "version": 1,
  "settings": {
    "language": "pt",
    "address": "https://games.example.com",
    "folders": [
      "/pc/games"
    ],
    "trayNoticeShown": true,
    "hasSearched": true,
    "noticesOff": true,
    "copiesFolder": "/pc/copies",
    "copiesPerItem": 4,
    "copiesMaxGb": 20,
    "usedCopyFolders": [
      "/pc/old"
    ],
    "autostartAsked": true,
    "knownVersion": "0.2.0",
    "updatingTo": "0.2.1",
    "lastUpdateCheck": "2026-12-30T10:00:00+00:00",
    "rocketLeague": {
      "enabled": true,
      "playerId": "Steam|1",
      "changes": [
        {
          "path": "/pc/rl/a.ini",
          "previous": "0"
        },
        {
          "path": "/pc/rl/b.ini",
          "previous": null
        }
      ]
    }
  },
  "games": [
    {
      "id": "11111111-1111-1111-1111-111111111111",
      "title": "A\u00E7\u00E3o \u003C1\u003E \u0026 \u0022dois\u0022",
      "store": "heroic",
      "path": "/pc/games/a",
      "steamAppId": 504230,
      "minutes": 90,
      "needsConfirmation": true,
      "status": "toConfirm",
      "isValidated": true,
      "isRemoved": false,
      "isProgram": true,
      "heroic": {
        "runner": "gog",
        "appName": "abc"
      },
      "shortcut": {
        "id": 4000000000,
        "program": "/pc/games/a/a.exe"
      },
      "recordNumber": {
        "appId": 5,
        "program": "/pc/games/a/a.exe"
      },
      "gameId": 7,
      "isNew": true,
      "coverUrl": "/library/7/cover/abc",
      "candidates": [
        {
          "catalogId": 3,
          "title": "A",
          "coverUrl": null,
          "releaseYear": 2020
        }
      ],
      "isDecided": true,
      "catalogId": 3,
      "saveChoice": {
        "kind": "file",
        "path": "/pc/saves/a.sav"
      },
      "saveHash": "AA",
      "saveSentAt": "2026-12-30T11:00:00+01:00",
      "saveQuestion": [
        {
          "path": "/pc/saves/b.sav",
          "bytes": 12,
          "changedAt": "2026-12-29T10:00:00+00:00",
          "hasSign": true,
          "isUnreadable": true
        }
      ],
      "lastSession": {
        "startedAt": "2026-12-30T09:00:00+00:00",
        "minutes": 30,
        "key": "22222222-2222-2222-2222-222222222222",
        "achievements": 2,
        "xp": 50,
        "isSaveUnchanged": true
      },
      "worldHashes": {
        "World One": "BB"
      },
      "playerQuestions": [
        {
          "world": "w",
          "name": "Mundo",
          "candidates": [
            {
              "id": "x",
              "file": "/pc/x.json",
              "name": null,
              "changedAt": "2026-12-28T10:00:00+00:00",
              "hours": 1.5
            }
          ],
          "hasSeed": true
        }
      ],
      "players": [
        "x"
      ],
      "worldsSince": "2026-12-27T10:00:00+00:00",
      "saveProblem": "tooLarge",
      "sessionRefusal": "game_not_found",
      "saveRefusal": "save_too_large"
    }
  ],
  "stores": {
    "isEpicLinked": true,
    "askedAt": "2026-12-30T10:00:00+00:00",
    "epicReadAt": "2026-12-30T10:00:01+00:00",
    "epicFailure": "sessionExpired",
    "steamReadAt": "2026-12-30T10:00:02+00:00",
    "steam": "notLinked",
    "sent": [
      {
        "gameId": 7,
        "store": "epic",
        "minutes": 5
      }
    ],
    "brought": [
      {
        "appName": "abc",
        "title": "A",
        "gameId": 7
      }
    ],
    "missing": [
      9
    ]
  },
  "removed": [
    {
      "titles": [
        "Velho"
      ],
      "catalogId": 2,
      "steamAppIds": [
        1
      ],
      "heroic": [
        {
          "runner": "legendary",
          "appName": "z"
        }
      ]
    }
  ]
}
""";

    private const string OutboxFile = """
{"version":1,"sessions":[{"key":"22222222-2222-2222-2222-222222222222","game":"11111111-1111-1111-1111-111111111111","startedAt":"2026-12-30T09:00:00+00:00","minutes":30,"sentMinutes":-1,"isOpen":false,"isHeld":false}],"saves":[],"reports":[{"session":"22222222-2222-2222-2222-222222222222","game":"11111111-1111-1111-1111-111111111111","minutes":30,"gameMinutes":120,"unlocked":[{"id":1,"xp":10,"metric":"hours","target":100,"difficulty":"Legendary","position":1,"positions":3,"steam":{"name":{"pt":"\u00C1s","en":"Ace"},"description":null,"iconUrl":"https://shared.akamai.steamstatic.com/a.png","percent":1.5,"isHidden":false}}],"awaitsSave":false}],"matches":[{"game":"11111111-1111-1111-1111-111111111111","result":{"key":"33333333-3333-3333-3333-333333333333","endedAt":"2026-12-30T12:00:00+00:00","won":true,"overtime":false,"goals":2,"shots":3,"assists":1,"saves":4,"demos":1,"touches":20,"score":500,"playlist":11,"feats":{"Goal":2},"left":false},"isHeld":false}]}
""";

    private const string CopiesFile = """
{
  "version": 1,
  "copies": [
    {
      "id": "44444444-4444-4444-4444-444444444444",
      "subject": "world:w",
      "kind": "world",
      "game": "11111111-1111-1111-1111-111111111111",
      "name": "Mundo",
      "from": "Prism",
      "folder": "/pc/copies",
      "fileName": "a.zip",
      "bytes": 10,
      "takenAt": "2026-12-30T12:00:00+00:00"
    }
  ],
  "waiting": [
    {
      "request": {
        "subject": "save:s",
        "kind": "save",
        "game": "11111111-1111-1111-1111-111111111111",
        "name": "A",
        "from": null,
        "source": "/pc/saves/a.sav",
        "hasSeed": true
      },
      "reason": "noSpace"
    }
  ]
}
""";

    private const string LibraryFile = """
{"version":1,"value":{"readAt":"2026-12-30T10:00:00+00:00","account":{"firstName":"Ana","lastName":null},"progress":{"xp":10,"level":1,"xpInLevel":10,"xpForNextLevel":90,"completed":1},"games":[{"id":7,"title":"C\u00E9leste","description":"d","genres":["rpg"],"releaseDate":"2018-01-25","cardColor":"Sea","status":"Playing","catalogId":5,"coverUrl":null,"createdAt":"2026-12-01T00:00:00+00:00","updatedAt":"2026-12-02T00:00:00+00:00","playTime":{"minutes":90,"selectedSource":"Steam","sources":[{"source":"Steam","minutes":90,"recordedAt":"2026-12-02T00:00:00+00:00"}]},"length":{"storyMinutes":1,"normalMinutes":2,"completeMinutes":null,"isEndless":false,"addOns":[{"name":"x","minutes":1}]},"hasOwnCover":true,"review":{"score":5,"text":"bom","reviewedAt":"2026-12-03T00:00:00+00:00"},"progress":{"completed":1,"total":3,"lastSaveAt":null},"rocketLeague":null}],"medals":[{"id":"m","group":"g","value":3,"tier":1,"goals":[1,5]}],"general":[{"id":"g","value":3,"tier":1,"earnedXp":5,"totalXp":10,"goals":[{"target":1,"tier":1,"xp":5}]}],"recent":[]}}
""";

    private const string GamePageFile = """
{"version":1,"value":{"readAt":"2026-12-30T10:00:00+00:00","game":{"id":7,"title":"C\u00E9leste","description":"d","genres":["rpg"],"releaseDate":"2018-01-25","cardColor":"Sea","status":"Playing","catalogId":5,"coverUrl":null,"createdAt":"2026-12-01T00:00:00+00:00","updatedAt":"2026-12-02T00:00:00+00:00","playTime":{"minutes":90,"selectedSource":"Steam","sources":[{"source":"Steam","minutes":90,"recordedAt":"2026-12-02T00:00:00+00:00"}]},"length":{"storyMinutes":1,"normalMinutes":2,"completeMinutes":null,"isEndless":false,"addOns":[{"name":"x","minutes":1}]},"hasOwnCover":true,"review":{"score":5,"text":"bom","reviewedAt":"2026-12-03T00:00:00+00:00"},"progress":{"completed":1,"total":3,"lastSaveAt":null},"rocketLeague":null},"achievements":{"total":1,"completed":0,"items":[{"id":1,"metric":"hours","tier":1,"target":100,"difficulty":"Easy","xp":10,"progress":5,"state":"InProgress","earnedAt":null,"steam":null,"source":"pc","position":1,"positions":2}],"isOutsideSteamAccount":true},"saves":[{"version":1,"fileName":"a.sav","sizeBytes":10,"uploadedAt":"2026-12-29T00:00:00+00:00","id":3,"reader":null}]}}
""";
}
