# Offline audiobook validation

The application keeps chapter MP3 files and a versioned catalog under its account-specific `LocalCacheFolder/OfflineAudio` directory. Files are available only after transfer completion and validation. Signed stream links are requested when work starts and are not stored in the catalog.

New transfers write to short, unique names such as `d.part` directly in the account folder. This removes the book directory and long chapter name from the BackgroundDownloader destination (64 characters for `d.part`). The catalog saves that relative filename for reattachment. Validation moves the completed file into its normal book/chapter location. Legacy nested partials and completed MP3 files remain supported, and logout removes the entire account folder including staged files.

## Using the feature

- Use the download icon on an audiobook cover to open its chapters without starting audio.
- Each chapter has download/retry, pause/resume, cancellation, and completed-download deletion controls.
- Downloads use unmetered connections and one active transfer. Pausing that transfer also holds the remaining queue.
- Use **فقط دانلودشده‌ها** to filter the library. A normal book tap resumes a locally saved chapter. If that chapter is unavailable offline, the chapter sheet opens so another downloaded chapter can be chosen.
- Stop the active chapter before deleting its downloaded copy. Deleting audio keeps listening progress.
- Logout cancels transfers and removes the account's offline audio and catalog. Listening progress is now account-scoped; old unscoped records remain in local settings but are not automatically assigned to an account.

The first version accepts direct HTTPS MP3 chapter links. Other media formats remain available through streaming. An expired link requires Retry, which rechecks access and obtains a fresh link. An OS transfer already started can survive the UI process; queued work that has not started needs the app to run again. A new transfer started without connectivity reports a retryable error.

Completion checks the file size and two complete MPEG Layer III frames after any ID3 tag. It does not require Windows music metadata or a reported duration, and is not a full-file decoder check. A successful transfer is recorded before finalization, so retry can validate and save its local file without downloading again. Older failed downloads with a renamed MP3 and matching known size are also revalidated on startup. Unmarked partial files are not promoted based on progress alone.

Failures display a fixed stage (`request-download`, `create-file`, `transfer`, `validate-file`, `rename-file`, or `save-catalog`) and Windows HRESULT. Exception messages and signed URLs are not included. Invalid files require a fresh transfer; a rename or catalog-save failure preserves completed audio for another finalization attempt.

The diagnostic code appears on its own selectable, left-to-right line above the error text, with text trimming disabled. Completion now distinguishes `read-response`, `check-response`, and `read-progress`; a rejected HTTP response reports `http-` followed by its numeric status. These changes make a device failure identifiable without exposing the signed download link.

## Last-played audiobook live tile

The primary Start tile updates when the native player enters Playing, for both streamed and downloaded chapters. Medium, wide and large tiles show the audiobook title over its cover; small tiles show the cover alone. If artwork is unavailable, the title is shown without an unrelated cover. Stopping playback keeps the last-played tile, while logout clears it.

Artwork is resized to a JPEG no larger than 310 pixels on its longest side and 200 KB, in `LocalFolder/Tile`. Tile XML references only these local images. Previously cached artwork can be reused after restarting offline; offline playback never fetches cover images. Updates are serialized and superseded cover requests are cancelled. No notification queue, expiry, push service or scheduled background task is needed for this last-played snapshot.

To check on Windows 10 Mobile: deploy the ARM app, pin Fidibo to Start, use a medium or wide tile and enable Live Tile if it was turned off. Play a book, return to Start, switch to another book, then test again offline and after closing the app. Verify that logout restores the static app tile.

## Running the checks

Run in PowerShell on Windows with the existing VS2017 tools and Windows SDK 10.0.15063:

```powershell
.\Tests\Run-OfflineAudioChecks.ps1 -ChapterPath 'C:\path\to\an-authorized-chapter.mp3'
```

The source-linked harness compiles the production player, file store, models, JSON helper and API client. It uses the real Windows `MediaPlayer` and `StorageFile` APIs with muted playback. It substitutes only the player's offline-catalog and progress dependencies. Any attempted HTTP request fails the offline checks.

The checks cover file size/frame validation, rejection of tag-only and truncated-frame files, recovery eligibility for completed transfers and legacy renamed files, rejection of unmarked partials, atomic catalog writes, account directory identity, path rejection, cached chapter selection, seeking, resume after player recreation, missing-chapter behavior, and audio deletion. The supplied sample is never changed. Temporary copies are deleted after successful checks.

## Validation performed on 2026-09-03

A chapter selected from the signed-in Fidibo library returned `audio/mpeg`, HTTP 200 and 43,286,020 bytes. A 4,096-byte range request returned HTTP 206 with the expected Content-Range. Its signed URL declared a 24-hour lifetime; waiting for actual expiry was not tested. The completed file opened through `MediaSource.CreateFromStorageFile` with a duration of approximately 2,704.59 seconds and played after a seek to 120 seconds. This test used a file source; system network settings were not changed.

Debug ARM and x86 builds and 45 Windows integration checks passed after the live-tile change. The tile checks use real image decoding, storage and XML generation, with a substituted notification publisher. They cover playback metadata, escaped Persian titles, image resizing/cache reuse, missing artwork, competing updates and logout during an update. Actual Start-screen rendering still requires the phone. No credentials, signed URLs or audiobook files are included in this repository.

A Windows 10 Mobile user reported failure after download progress reached 100%, then supplied `transfer: 0x800700CE`. Microsoft defines its Win32 code 206 as `ERROR_FILENAME_EXCED_RANGE` (filename or extension too long). Short staging paths now address the deeply nested transfer destination; successful completion on the phone remains to be verified. The earlier removal of the music-properties gate did not resolve the reported transfer error. The harness tests the production store, staging-name persistence, cleanup, movement and recovery eligibility, but substitutes the transfer service; it does not verify actual background-transfer reattachment or finalization retries on Mobile.

## Device acceptance checks still required

These are not covered by the harness's dependency substitutes:

1. Download a chapter in the actual app, pause/resume/cancel it, and retry after a connection failure.
2. Close or terminate the app during a transfer, reopen it, and verify reattachment without duplicates; also allow a transfer to complete while the UI is absent.
3. Restart offline, find a partially downloaded book, resume/seek a completed chapter, and use lock-screen controls on Windows 10 Mobile.
4. Test metered-network pauses, disk-full failures, an expired media link, and logout/account switching during a download.

The feature does not add an offline licensing protocol. It uses the existing receive check before downloads and stores complete MP3 responses; a future protected-media/offline-license API would require a separate implementation.
