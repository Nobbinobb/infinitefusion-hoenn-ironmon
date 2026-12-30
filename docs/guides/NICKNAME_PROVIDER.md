# Build a nickname provider

A nickname provider is a local app that suggests names when Ironmon asks the
player to name a Pokémon. You can draw names from a list, poll your audience,
or call a service of your choice. **Your app connects to the tracker.** The
tracker sends a request, your app suggests names or passes, and the tracker
reports what happened. The game handles editing and applying the names.

This guide covers provider protocol **v1** in Ironmon **0.12.0**. Use the same
build of the game scripts and tracker. If **Nickname provider** is missing,
[update the test build](INSTALLATION.md) with the latest Setup.

[Working example](#working-python-provider) · [Connection](#connection-and-framing) ·
[Handshake](#handshake) · [Requests](#requests) · [Replies](#replies) ·
[Results](#results-and-rerolls) · [Testing](#testing-and-troubleshooting)

## Connect your first provider

1. Open **Settings → Features → Game session → Nickname provider** in the
   tracker. Enable it and open **Configure → Connection**. You can pair with
   the game closed.
2. Select **Copy setup code**. Paste it into your provider. Keep it private.
   A provider that has this code can connect and receive the shared data.
3. Start the provider and check that its display name appears in **Connection**.
   Only one provider can be active. A connected app can sit idle indefinitely.
4. For a first test, leave **Apply names** on **Confirm**. Under **Naming**,
   enable **After starter selection** or **After a pivot**. In the game,
   enable **Prompt Nicknames**. Trigger a matching prompt. With **Ask first**,
   opt in when prompted.
5. Review the suggestion. Apply it, edit it, reroll it or skip. A successful
   connection alone does not generate a sample request.

## Working Python provider

Save this example as `pantry_names.py` and run `python pantry_names.py` in a
terminal with Python 3.10 or later. It uses only the standard library. The
hidden prompt accepts your setup code. Stop with Ctrl+C. This small example
asks for the code on each launch and exits on a disconnect.

Replace `suggest` to change how names are chosen. The example uses a fast local
list. For human input or a remote API, see [Handling slow sources](#handling-slow-sources).

```python
import base64
import getpass
import hmac
import json
import random
import re
import socket

POOL = ["Toast", "Jam", "Pickle", "Mochi", "Biscuit", "Pepper", "Orbit"]


def read_frame(lines, limit):
    raw = lines.readline(limit + 2)
    if not raw:
        raise EOFError("Tracker disconnected")
    if len(raw) > limit + 1 or not raw.endswith(b"\n"):
        raise ValueError("Incomplete or oversized frame")
    return json.loads(raw.decode("utf-8"))


def send_frame(sock, frame, limit):
    raw = json.dumps(frame, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    if len(raw) > limit:
        raise ValueError("Frame too large")
    sock.sendall(raw + b"\n")


def suggest(request):
    targets = request["targets"]
    avoid = {member.get("species") for member in request["members"]}
    pool = [n for n in POOL if len(n) <= request["max_length"] and n not in avoid]
    if len(pool) < len(targets):
        return {"type": "pass", "id": request["id"]}
    picks = random.sample(pool, len(targets))
    return {"type": "suggestion", "id": request["id"],
            "names": [{"slot": s, "name": n} for s, n in zip(targets, picks)]}


def run(code):
    match = re.fullmatch(r"IM1-([1-9][0-9]{0,4})-([A-Za-z0-9_-]{43})", code.strip())
    if not match or int(match[1]) > 65535:
        raise ValueError("Copy the full setup code again")
    key = base64.urlsafe_b64decode(match[2] + "=")
    if base64.urlsafe_b64encode(key).decode("ascii").rstrip("=") != match[2]:
        raise ValueError("Invalid key encoding")

    with socket.create_connection(("127.0.0.1", int(match[1])), timeout=5) as sock:
        with sock.makefile("rb") as lines:
            first = read_frame(lines, 1024)
            if first.get("type") != "challenge" or first.get("version") != 1:
                raise ValueError("Expected a v1 challenge")
            nonce = base64.b64decode(first["challenge"], validate=True)
            if len(nonce) != 32:
                raise ValueError("Invalid challenge length")
            proof = base64.b64encode(hmac.digest(key, nonce, "sha256")).decode("ascii")
            send_frame(sock, {"type": "hello", "version": 1,
                              "name": "Pantry Names", "proof": proof}, 1024)
            decision = read_frame(lines, 1024)
            if decision.get("type") != "accepted":
                raise ValueError(decision.get("error", "Unexpected handshake response"))

            sock.settimeout(None)
            print("Connected. Waiting for the game.")
            while True:
                frame = read_frame(lines, 8192)
                if frame["type"] == "request":
                    send_frame(sock, suggest(frame), 8192)
                elif frame["type"] == "result":
                    print(frame["id"], frame["status"], frame["slots"])


if __name__ == "__main__":
    try:
        run(getpass.getpass("Tracker setup code (hidden): "))
    except (OSError, EOFError, ValueError, KeyError) as error:
        raise SystemExit(str(error)) from None
    except KeyboardInterrupt:
        pass
```

## Connection and framing

Use a plain TCP client on IPv4 loopback (`127.0.0.1`). The tracker listens.
There is no HTTP or WebSocket upgrade. Use the port in the code. The default
provider port is `38522`. The separate game connection on `38521` uses
[different messages](../../tracker/PROTOCOL.md#game-nickname-events).

| Phase | Maximum UTF-8 bytes before LF | Time limit |
| --- | ---: | --- |
| Handshake | 1,024 per line | Five seconds for the entire exchange after connecting |
| Connected | 8,192 per line | Each request has its own `response_seconds` |

- Send one UTF-8 JSON object per line, terminated by a single LF (`0x0A`).
  Flush each line. Omit a byte order mark, indentation and blank lines.
  Use the exact field names and lower-case message types shown here.
- TCP is a byte stream. One read may contain half a character, part of a line,
  or several complete lines. Buffer bytes until LF, decode one line, and keep
  the remainder. **Keep the same reader after authentication.** The first
  request can arrive in the same read as `accepted`.
- Only send `hello` during authentication and `suggestion` or `pass` in response
  to a request. No polling, heartbeats, acknowledgements or goodbye frames.
  Close the socket to disconnect.
- Use unique JSON keys. Omit extra fields, especially during the handshake.
  Allow additional context fields when reading requests. Treat IDs as opaque
  strings, even if they look like numbers.

## Handshake

The setup code has the format `IM1-<port>-<key>`. Trim surrounding whitespace,
then split on the **first two hyphens only**. The decimal port has no leading
zero. The key is 32 random bytes encoded as 43 characters of **unpadded
Base64url**. A hyphen or underscore can occur inside it. Add one `=` when
decoding with a library that requires padding.

### Reproducible example

These are public test bytes for checking your implementation offline. Never
use them as real credentials. The example key is bytes `E0` through `FF` in
order. The challenge is bytes `00` through `1F`.

```text
IM1-38522-4OHi4-Tl5ufo6err7O3u7_Dx8vP09fb3-Pn6-_z9_v8
```

**1. Tracker → provider.** Wait for a fresh challenge. Verify version `1`
and decode the challenge using standard Base64. Expect 32 bytes.

```json
{"type":"challenge","version":1,"challenge":"AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8="}
```

**2. Provider → tracker.** Compute `HMAC-SHA256` with the decoded setup key
as the key and the decoded challenge bytes as the message. Encode the raw
32-byte digest using **standard Base64 with padding**. The proof covers only
the raw challenge. Do not send the setup code, the key, or a hex digest.

```json
{"type":"hello","version":1,"name":"Pantry Names","proof":"KnchxkBv1xL+obke2b1nCpqHmx5kMFS7+YsS/dAnLOs="}
```

`name` is your app's display name, shown to the player. Use 1–64 UTF-16 code
units after trimming, with no control characters. A setup code is never a
valid display name.

**3. Tracker → provider.** Wait for acceptance before handling requests.

```json
{"type":"accepted"}
```

On refusal the tracker can send an error and close the connection.

```json
{"type":"error","error":"busy"}
```

| Error | What to do |
| --- | --- |
| `busy` | Another app owns the connection. Stop it or wait before reconnecting. |
| `invalid_key` | Verify the test vector and copy the current setup code again. |
| `unsupported_version` | Check both programs' protocol versions. Stop reconnecting until they match. |
| `invalid_greeting` | Check the JSON schema, name, encoding and proof length. |

A timeout, malformed greeting or closed listener can also end the connection
without an error frame. Start a fresh handshake on each connection. Never reuse
a proof.

### Reconnecting and protecting the code

The tracker remembers its enabled state and pairing. A provider that should
reconnect on launch can keep the code in its operating system's credential
store. Retry a closed socket or unavailable listener with increasing delays,
for example 1, 2, 4, 8, then 15 seconds. Stop on explicit disconnect. Discard
open requests when the connection ends. There is no replay or resume step.

Disabling the provider in the tracker pauses it while preserving the code.
Changing the port requires copying the updated code. **Replace setup code**
revokes the previous key, disconnects the app and clears the saved nickname
replacements. The display name alone grants no access.

The challenge authenticates the provider to the tracker. Traffic is local
plaintext. Keep the listener on loopback. Keep the code, key and proof out of
logs, URLs, source control and third-party APIs. If your app relies on another
service, explain what it sends and share only the fields that service needs.

## Requests

**Tracker → provider.** A single request for one nickname looks like this.

```json
{"type":"request","id":"a1","targets":[1],"members":[{"slot":1,"species":"Pikachu","form":0,"level":12,"types":["ELECTRIC"],"fusion":false,"gender":"female","nature":"Jolly","shiny":false,"height":4,"weight":60,"egg_groups":["Field","Fairy"],"category":"Mouse"}],"max_length":16,"response_seconds":5}
```

IDs are shortened in these examples. An equally valid request with sharing
turned down can contain just the slot.

```json
{"type":"request","id":"a2","targets":[1],"members":[{"slot":1}],"max_length":16,"response_seconds":5}
```

| Field | JSON type | How to use it |
| --- | --- | --- |
| `type` | string | Always `request` for a naming attempt. |
| `id` | string | Echo unchanged. Each attempt, retry and reroll gets a new ID. |
| `targets` | array of integers | One or two distinct slot numbers. Supply exactly these names. |
| `members` | array of objects | One or two Pokémon in slot order. Doubles include both even on a single reroll. |
| `max_length` | integer | Maximum playable length per nickname, currently 16 characters. |
| `response_seconds` | integer | Time available for this attempt, in seconds. Reply early enough for delivery. |

### Member fields and sharing

**Only `slot` is guaranteed.** Treat a missing field as unknown. Do not equate
an absent `shiny` with `false` or an absent `form` with `0`. Strings such as
species names are for display and can vary with language and game data.

| Field | JSON type | Meaning |
| --- | --- | --- |
| `slot` | integer | One-based position in this prompt, `1` or `2`. It is not a permanent Pokémon ID. |
| `species` | string | Displayed species name, including a fusion's name when applicable. |
| `form` | integer | Form number, controlled by the same sharing option as species. |
| `level` | integer | Current level. |
| `types` | string array | Active type identifiers, for example `["WATER","FLYING"]`. |
| `fusion` | boolean | Whether the Pokémon is a fusion, including a triple fusion. |
| `gender` | string | `male`, `female` or `genderless`. |
| `nature` | string | Nature name, if available. |
| `shiny` | boolean | Current shiny status. |
| `height` | integer | Species height in decimeters. Divide by 10 for meters. |
| `weight` | integer | Species weight in hectograms. Divide by 10 for kilograms. |
| `egg_groups` | string array | Egg group identifiers. The array can be empty. |
| `category` | string | Pokédex category text. |
| `components` | string array | Original body and head names, in that order. Only available for a player-created fusion with both originals known. |

**Sharing → Basic** permits species, form, level, types and fusion.
**Full** is the default and permits all listed fields when available.
The player can customize the selection. Moves, abilities, save identifiers,
run IDs, the replacement table and other tracker settings stay private.

## Replies

**Provider → tracker.** Send exactly one reply per request. To suggest a name
for `a1`, send one `suggestion` object.

```json
{"type":"suggestion","id":"a1","names":[{"slot":1,"name":"Toast"}]}
```

`names` is an array of objects. Each has an integer `slot` and a string
`name`. Include every target exactly once, in either order. Never send
one reply per member. To decline all targets for `a2`, send `pass` with
no `names` field. Even an empty array invalidates a pass.

```json
{"type":"pass","id":"a2"}
```

The first recognized reply with the current ID consumes the attempt, even if
its names are invalid. Do not send a corrected reply under that ID. A new
`request` is your invitation to try again.

### What makes a name valid?

For names ready to apply, send NFC text of 1 to `max_length` characters with
no leading or trailing spaces. A name must differ from the displayed species
name (case-sensitive). Use the characters below plus an ordinary interior
space. The line breaks only separate the groups.

```text
ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz
ÀÁÂÄÃÆÈÉÊËÇÌÍÎÏÑÒÓÔÖÕÝÙÚÛÜàáâäãæèéêëçìíîïñòóôöõýùúûü
0123456789.,!?-♂♀'
```

The tracker and game perform different checks.

1. **Reply structure and safety.** A missing, extra or duplicate slot, a
   non-string name, a blank name, more than 128 Unicode scalar values, or
   Unicode control, format, line or paragraph separator characters
   (`Cc`, `Cf`, `Zl`, `Zp`) invalidates the whole suggestion. The tracker reports
   `rejected`. A `pass` carrying `names` is also rejected.
2. **Saved edits.** The tracker can replace an exact, case-sensitive match
   with the player's saved correction. Otherwise it normalizes the suggestion
   to NFC. For example, `Blue_Berry` can become `Blueberry` when a matching
   correction exists. A player can disable replacements or change how edits
   are remembered.
3. **Playable name.** With **Show for correction** (default), a safe but
   unplayable name such as `Blue_Berry` or a 17-character name can appear in
   the editor. It cannot be applied until fixed. With **Reject and retry**,
   an invalid name rejects the attempt, including the other target in a pair.
   An invalid name is never automatically applied.

Malformed JSON, unsupported provider commands, duplicate JSON keys, excessive
nesting (more than four levels), missing or empty IDs and oversized lines can
end the connection. A recognized reply with a different nonempty ID is ignored.

## Results and rerolls

**Tracker → provider.** A `result` reports the outcome for the listed `slots`
of an earlier request. It requires no reply. For example, if the player
applies a name for `a1` and the provider later passes on `a2`, the two
notifications look like this.

```jsonl
{"type":"result","id":"a1","status":"applied","slots":[1]}
{"type":"result","id":"a2","status":"passed","slots":[1]}
```

| `status` | Meaning for the listed slots |
| --- | --- |
| `applied` | The game applied a name. The player may have edited it or used a saved correction. The final spelling is private. |
| `skipped` | The player skipped naming. |
| `rejected` | The suggestion did not pass validation. A retry may follow. |
| `rerolled` | A newer suggestion replaced this draft for these slots. |
| `cancelled` | The attempt was cancelled, for example when switching to manual entry or ending the session. |
| `timeout` | The response or review deadline expired. |
| `passed` | The tracker received the provider's `pass`. |

### Doubles with a one-slot reroll

Both names are applied together. A reroll can replace just one of the drafts.
This transcript uses the same IDs throughout each attempt.

**Tracker → provider**, initial pair.

```json
{"type":"request","id":"b1","targets":[1,2],"members":[{"slot":1,"species":"Pikachu","form":0},{"slot":2,"species":"Eevee","form":0}],"max_length":16,"response_seconds":5}
```

**Provider → tracker**, one reply for both targets.

```json
{"type":"suggestion","id":"b1","names":[{"slot":1,"name":"Toast"},{"slot":2,"name":"Jam"}]}
```

**Tracker → provider**, the player keeps Toast and rerolls the second slot.
Both members still appear. The request tells you which slot to replace.

```json
{"type":"request","id":"b2","targets":[2],"members":[{"slot":1,"species":"Pikachu","form":0},{"slot":2,"species":"Eevee","form":0}],"max_length":16,"response_seconds":5}
```

**Provider → tracker**, reply for slot 2 only.

```json
{"type":"suggestion","id":"b2","names":[{"slot":2,"name":"Marmalade"}]}
```

**Tracker → provider**, the new draft replaces Jam and the player applies
the pair. These are three separate messages.

```jsonl
{"type":"result","id":"b1","status":"rerolled","slots":[2]}
{"type":"result","id":"b1","status":"applied","slots":[1]}
{"type":"result","id":"b2","status":"applied","slots":[2]}
```

Keep reading while the player decides. Waiting for the final outcome of `b1`
before answering `b2` would cause a timeout. If you track outcomes, keep a set
of unsettled slots per ID. Remove just the reported slots and retire the ID when
the set is empty. Results are best effort. A connection loss can prevent delivery.
No final name or player identity is sent back.

A full reroll requests `[1,2]` again with a fresh ID. With **Individual rerolls**
off, players reroll the entire pair. If a reroll fails, the game keeps the old
drafts. Use `targets` for every attempt, even when two members are present.

## Timing and player choices

| Setting | Default | Effect |
| --- | --- | --- |
| Request names | Ask first | Automatic sends a request immediately at an eligible prompt. |
| Apply names | Confirm | Automatic can apply a valid initial suggestion immediately. Rerolls return to review. |
| Response time | 5 seconds | 1–600 seconds for each attempt, also sent as `response_seconds`. |
| Attempts per request | 3 | 1–10 total attempts including the first. Rejection or timeout may start another attempt. |
| Review time | 0 | 0 means unlimited. A nonzero limit of 1–600 seconds can expire during review and leave names unchanged. |
| Individual rerolls | On | Allows a single slot or the entire pair to be rerolled. |
| After starter selection / After a pivot | Both on | Controls which prompts use the provider. |
| If unavailable | Manual entry | A pass, unavailable app or exhausted attempts can fall back to manual naming or skip, as configured. |

A `pass` ends the current attempt chain without waiting for retries. The
review timer is separate from the provider's deadline. A player can cancel
while you are working. Do not infer success from the absence of an error.

### Handling slow sources

For an audience poll or a web service, start a deadline when you read
`request`, use a monotonic clock and allow time for delivery. The game may
already have started its timer. If you have no answer in time, send `pass`
before the deadline. Keep reading the socket while external work is pending.
Cancel stale work on a matching result, a superseding request or a disconnect.
Serialize outgoing writes so concurrent callbacks cannot mix two JSON lines.

## Testing and troubleshooting

| Test or symptom | What to check |
| --- | --- |
| Can't connect | Enable the provider. Copy the full code again if the port changed. Connect to IPv4 loopback on the same computer. |
| Connected but idle | Check **Prompt Nicknames**, starter and pivot settings, and **Ask first**. There is no request until an eligible prompt. |
| Missing member details | Test with `{"slot":1}`. Check **Sharing**. A fusion may have no known components. |
| Repeated requests | Check each new ID. Verify all target slots and the name alphabet. Review the player's invalid-name and attempt settings. |
| Wrong slot on reroll | Try `targets:[2]` with two members. Return only slot 2. |
| Want to test correction | Use `Blue_Berry` with no saved rule, then repeat after saving a correction. Compare **Show for correction** with **Reject and retry**. |
| Want to test fallback | Send `pass`, send an empty name, withhold a reply, then disconnect during a request. Each tests a different path. |
| First request missing | Test a split line and `accepted` plus `request` in one TCP read. Check for dropped buffered bytes and missing LF or flush. |
| Slow audience vote | Increase **Response time** or have names ready in advance. Return `pass` if the vote cannot finish in time. |

For the exact implementation, see the [handshake](../../tracker/src/Tracker/Ironmon.Tracker.Protocol/Nicknames/NicknameProtocol.cs),
[message codec](../../tracker/src/Tracker/Ironmon.Tracker.Connection/Nicknames/NicknameMessages.cs),
[session](../../tracker/src/Tracker/Ironmon.Tracker.Connection/Nicknames/NicknameSession.cs)
and [game naming flow](../../src/nicknames/Session.rb).
