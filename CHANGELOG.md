# Changelog
All notable changes to Sloperator are written down in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.6.2] - 2026-12-18
### Changed
- **The default prompt limits MCP-first discovery to structured project authoring and automation.** Ordinary
  visible-GUI tasks follow the screenshot-first guidance instead of requiring an official MCP server or CLI search.

## [1.6.1] - 2026-12-08
### Added
- **`sloperator-cli` for scripts and AI agents.** `publish.ps1 -Cli` and `publish.sh --cli` build it as one small
  file. Put next to Sloperator, it runs a task with the app's settings. `--quiet` prints only the answer and
  where the full log is, and `--help` explains every option.
- **See and stop what the agent left running.** When a chat's commands leave programs running, a chip
  over the message box shows how many there are and how much memory they take. It turns red when they take a
  lot. Click it for the list, with Stop on each one. When you leave or delete such a chat, Sloperator asks
  whether to stop them or keep them running.

### Changed
- **Updates** is the first section in Settings → General, and **Text recognition** the last in Settings → Advanced.

### Fixed
- **Stopping or deleting a chat cleans up its remembered running programs.** Stop removes ended programs from the
  saved state immediately; deleting a chat discards its state whether you stop or keep its programs.
- **The running-programs button has a meaningful accessibility name** instead of its layout container's name.
- **Long running-program lists scroll** instead of pushing later rows and the message box out of the window.
- **Linux: a program the agent started no longer takes Sloperator down when the PC runs out of memory.**
  Its commands run apart from Sloperator, so the system ends only that program. The agent is also told what
  each command left running and how much memory it takes, so it can close what it no longer needs.
- **Clicks on KDE Plasma under Wayland land on the exact pixel.** They were up to one pixel low and to the right
  towards the bottom and right of the screen, and a click on the very spot of the one before could go nowhere.
- **Reopening a long chat from History keeps the original and later prompts.** Trimming old tool work from the
  window no longer drops those prompts from the saved chat.
- **Programs you chose to keep running are still listed after restarting Sloperator.** Reopening their chat brings
  back the running-programs chip and its Stop controls.

## [1.6.0] - 2026-12-05
### Added
- **Linux.** Sloperator runs in X11 sessions and on KDE Plasma under Wayland: it sees the screen and the
  windows, uses the mouse and keyboard, types in any language on X11 (US English and Russian layouts under
  Wayland), stops on Pause/Break, waits while you use the mouse and keyboard, shows notifications, plays
  sound and finds text with Tesseract. The README says how to set it up. The click log, the ring where it
  clicked and the frame round the screen with its Pause/Break tag show as on Windows, and stay out of the
  agent's screenshots.
- **Linux builds.** `scripts/publish.sh` makes a portable, single-file Linux executable, or a
  self-contained folder with `--folder`.
- **The agent can look through a long recording without watching it.** It finds where the sound is silent or
  loud, where the picture cuts, stands still or is busy, and sees frames across it with their times, so it can
  pick the highlights of a long video itself. It can also look closely at any moment of a video.
- **Cut the silences out of a recording in one step.** Ask for the dead air to be removed from a talk, a
  tutorial or a screen recording, and each silence of 0.7 seconds or more is cut out.
- **Vector and 3D pictures and clips.** Pictures and video now come from three things: ComfyUI for photos,
  paintings and illustrations, SVG for icons, logos, diagrams and motion graphics (moving with SMIL), and Three.js
  for 3D scenes. The agent writes an SVG or a Three.js page and turns it into a PNG, or into an MP4 clip when it
  moves, frame by frame in Edge on your PC, however heavy the scene. Three.js loads from its CDN and, offline,
  from a copy built into Sloperator.
- **Vector and 3D pictures in the Image editor.** A picture there can now be an SVG or a Three.js scene as well as a
  ComfyUI one: say what you want, and an icon, a logo or a diagram is drawn as vector art, each change a new version
  beside the earlier ones. A version drawn this way keeps its scene: **Prompt metadata** shows it, picking the
  version or marking a part of it and saying what to change changes the scene itself (so the rest stays exactly as
  it was), and **Show its SVG in folder** on the version's right-click menu finds the vector file.
- A picture with see-through parts, such as an icon with clear corners, is shown over a checkerboard in the Image
  editor, so you can see what is clear.
- **Edit pictures yourself in the Image editor.** An **Edit** line over the versions: **Crop** to the box you drag
  over the picture, **Turn left**, **Turn right**, **Mirror** and **Flip**. Each is a new version at once; the
  earlier ones stay.
- **Exact picture edits from the chat.** Ask the agent to crop, resize, turn or mirror a picture, make it black and
  white, brighter or with more contrast, or save it as a JPG, PNG or WebP: it does so to the pixel, in a moment,
  without a model drawing the picture again. The picture you gave stays as it was.
- **3D model files.** Asked for a 3D model, the agent builds it in Three.js and saves a .glb you can load anywhere
  (under a minute with Claude Haiku). For a realistic one, of a real thing or to match a picture, it uses ComfyUI's
  TRELLIS.2 instead, never Hunyuan3D.
- **Video editing.** Ask for it in the chat, or right-click a clip in the Video editor: trim a clip's start, slow it
  down or speed it up, play it backwards, freeze a frame, crop it, zoom or pan slowly over it, make it black and
  white, sepia, warm, cool or vintage, brighter or darker, with more or less contrast or colour, mute it, and pick
  from 40 transitions into it (wipes, slides, a circle, a clock, pixels, fades through black or white). **Split at
  the playhead** (Ctrl+B) cuts a clip in two, **Trim start** and **Trim end to the playhead** cut a clip's start or
  end off, **Move earlier** and **Move later** change the clips' order, and **Duplicate** copies a clip or a title.
  Space plays the video from the playhead or pauses it, the arrow keys move the playhead a frame (with Shift a
  second), and Home and End take it to the start or end.
- **More ways to edit a clip:** turn it a quarter turn or mirror it (footage filmed on its side), show a clip of
  another shape whole, with black bars or over a blurred copy of itself, instead of cutting its edges off, and
  add effects: blur, sharpen, vignette, film grain, negative, pixelate. A clip's menu also sets how loud its own
  sound is and how long the transition into it takes, and the rows' menus turn the video's fade in and out and
  captions on or off. Ask for any of it in the chat too.
- **Delete, copy and paste in the Video editor:** Delete removes the clip, title or sound you picked, Ctrl+D duplicates a
  clip or a title, Ctrl+C and Ctrl+V copy a clip to after the clip under the playhead. **Ctrl+Z brings what you deleted
  back** as it was, with its files; they go to the Recycle Bin only once the edit can't be undone any more. Click a
  title to pick it and see it in the viewer.
- **Save this frame as a picture** on the Video clips row's right-click menu puts the frame under the playhead in
  the Image editor, as a poster or a still to work on.
- A clip in the Video editor says how it is edited under its pictures ("black and white, vignette, turned").
- A title or a sound dragged near a clip's start, the video's end or the playhead snaps to it.
- **The Video editor shows what you edit as you edit it.** Its viewer shows the video under the playhead: move the
  playhead, or click a clip, and you see that frame with the clip's speed, look, turn, crop, zoom and effects, the
  transition into it and the titles over it. **Play** plays the clips themselves with their sound, where it
  showed one still picture a clip. Change a clip from its menu and the viewer follows at once, with no need to
  make the video first.
- **Titles and overlays.** A **Titles** row in the Video editor: right-click it to add words over the video, drag a title
  or its edges to time it, double-click it to change its words, and from its menu place it (centre, top, bottom,
  lower third, a corner), slide it in, and pick its size, colour and font. The agent can also put a logo, a picture
  in picture, an animated SVG title or captions of the lines over the video, take a green screen out, and fade or
  slide words in. A sound's menu fades it in or out and sets how loud it is.
- **Make the video** joins your edits in seconds, right in the Video editor, when every clip is already made.
- **Undo and Redo in the Video editor:** Ctrl+Z takes back your last edits there (not the agent's), a clip's length or
  a sound dragged too, and Ctrl+Y makes them again; both are on the rows' right-click menus. Videos and pictures dropped on the clips become
  clips, and on the titles, pictures over the video.
- **Voice-overs.** Ask for narration over a video and the agent says it in the voice you describe, with the music
  going quieter under it.
- **Your own clips, pictures and scenes as shots.** A clip in a video can be a video or picture of yours, or an
  animated SVG or Three.js scene, with no model making it.
- **Export.** The finished video can be saved as a smaller MP4, a WebM, a MOV, a GIF, its sound alone as an MP3, or
  cut to another shape, such as a vertical one. Sounds fade in and out, and the video's own fades can be set or
  turned off.
- **Videos need nothing installed.** Joining a video, turning an animated SVG or Three.js scene into a clip, making
  a clip from a picture or from a MOV, WMV or AVI of yours, and exporting as an MP4 of any size, a GIF or a WAV are
  now done with what Windows has. Before, each stopped with "needs ffmpeg" until you downloaded it. ffmpeg is still
  used when it is there; only a WebM, a MOV or an MP3 needs it.
- **Animated GIFs** of an SVG or Three.js scene, with a clear background when you ask for one.
- **Subtitles beside the video.** When a video has spoken lines or a voice-over, making it also writes them as a
  subtitle file next to it (the video's name with .srt), which players show and sites take as its subtitles.
- **A line round a title's letters** (**Line round the letters** on a title's menu, or ask the agent for outlined
  or meme-style words), so the words read over any picture.
- **Animated GIFs in videos.** A GIF can be a clip of a video or lie over it as a sticker that keeps its clear
  background and plays round, and the agent can turn a GIF into an MP4. Drop one on the Video editor's rows as
  you would a video.
- **Captions, arrows and frames on your photos.** Asked to write on a picture or point at something in it, the
  agent draws over the picture itself as vector art and saves the result; the photo can be anywhere on your PC.
- **Export** on the Video clips row's right-click menu in the Video editor saves the made video as a smaller,
  upright (for a phone) or square MP4, a GIF, or its sound alone, into the video's Exports folder, and shows it
  there.
- **Cut on the beat.** The Video editor finds the beat of a song or a music file of yours and marks each beat
  with a tick under its waveform. Drag a clip's end, a title or a sound near a beat and it snaps to it. Ask the
  agent to cut a video on the beat and it reads the song's tempo and where its beats fall, and makes the clips
  that long.
- **Quick edits of a video file.** Ask to trim a video, turn it upright, speed it up, crop it, make it a GIF or
  half the size, and the agent does it in one step, without making a video in the Video editor for it. Your file
  stays as it was; the result is a new file beside it. A picture works too: ask for a five second clip or a GIF
  of a photo with a slow zoom over it.
- The Video editor's viewer shows every transition as it will look (a wipe from its own side, slides, circles, a
  clock's hand, blinds and the rest), film grain, sharpening, a green screen taken out, and an animated SVG or
  Three.js scene laid over the video. **Play** there now sounds as the made video will: the music going quieter
  under a voice, one clip's sound fading into the next, a clip sped up or slowed keeping its pitch, a reversed
  clip heard backwards.
- **More kinds of picture open.** TIFF (a scanner's, a print shop's), TGA and DDS (a game's textures) and, on a PC
  that has Windows' extensions for them, a phone's HEIC and AVIF: they show in the chat and the File inspector,
  and the agent can look at them, crop them and save them as PNG or JPEG.

### Changed
- **A video made only of your own footage takes its size and frame rate from the footage.** It was made at
  1280x720 and 24 frames a second unless told otherwise, so 30 fps footage lost one frame in five and a phone's
  upright clip was cut to a strip across its middle. The same when you drop a clip on a new video.
- **A clip cut from a video of yours is read from the video itself.** Nothing is copied or converted for it, so
  cuts from a long recording are ready at once and take no extra disk space. Three cuts from a 20-minute MKV took
  ten minutes to prepare and 2.3 GB; they take no time and no space now.
- The agent no longer draws pictures with Python, Pillow, matplotlib or Blender unless you ask for them. A chart in
  a workbook stays a real Excel chart; a picture in a Word, PowerPoint or PDF file is made one of the three ways.

### Fixed
- **Auto effort never adapts below Medium.** On a model offering Low, High and Max, Auto starts at High instead of
  resolving Medium to Low; refusal retries keep the same floor. If no Medium-or-higher level is available, Auto sends
  no explicit effort. A manually selected Low and the Auto evaluator's own Low effort are unchanged.
- **Kimi K3.1 Pro's effort dropdown offers only Low, High and Max,** the levels Moonshot lists,
  instead of offering Medium and Extra high too.
- **Auto stays on regular Kimi K3.1 Pro.** Exact model ties use deterministic ID order on every
  server instead of a server's varying list order. Highspeed remains available to pick yourself.
- **PDFs with letters beyond plain English** were not written on Linux; they are now.
- **The Audio editor** at times said "Nothing on this PC can play this sound" of a sound it could play.
- A clip made from a picture of yours, or from a drawn scene with small things moving over a still background,
  is no longer reported as "it hardly moves", which sent the agent off to fix scenes that were right.
- **Photos taken with a phone held upright no longer lie on their side.** They are shown the right way up in the
  chat, the File inspector and the Image and Video editors, the agent sees them that way, and a video made of them
  has them upright.
- **Asked to look at several pictures at once, the agent saw only the last of them.** It read the others again, or
  saved copies of them to look at. It now sees every picture it opens in one step.
- A picture given to ComfyUI that it has no reader for (a phone's HEIC, a game texture), or would read paler than
  it is (an iPhone's photo), is handed to it as a plain PNG, so what is made from it keeps the photo's colours.
- **Photos from a phone or a camera looked duller than they are.** Those in a wider colour range (an iPhone's
  Display P3, a camera's Adobe RGB) had their reds and greens weakened, and a copy the agent cropped or converted
  kept the dull colours. They are shown and saved as they look now.
- **Most videos played with the picture a little behind the sound** (about a tenth of a second, in the chat's
  player, the Video editor and a video joined without ffmpeg): any MP4 or MOV that didn't come straight from a
  phone. The two are together now, in MKV, WMV and broadcast (.ts) files too.
- **A phone video filmed upright is upright at its own size.** It was shown small, in the middle of a wide black frame.
- A DVD's or an old camcorder's video is shown at its real width, not squeezed.
- An MKV video lost every second frame and played jerkily.
- **Colours of some videos were a little off**: reds too orange, greens too dark in videos written in the older
  colour standard (many Android phones' videos, DVDs, most small videos). They are read as the file says now.
- A video with low-quality sound (22 kHz AAC) played its sound twice as fast and high.
- A video in 10-bit H.264 froze whatever tried to show it. It now says it can't be read, and why.
- A clip in 5.1 surround lost its speech in a video joined without ffmpeg; all its channels are mixed in now.
- A video or a sound in 5.1 surround played without its speech in the chat and in the editors.
- **A cut played backwards plays its own seconds backwards.** It played the last seconds of the file it was cut
  from.
- The check of a clip cut from a long video, the pictures of each cut and a frame that goes on from a clip were
  taken from the whole file. They are taken from the seconds the clip shows.
- WMV, 3GP, FLV, TS and MPG files can be clips. A WMV named as a clip's file was taken for a picture.
- With ffmpeg, joining cuts from a long recording read the recording from its start for each cut.
- A cut that starts between two frames began one frame late in a video joined without ffmpeg.
- A video dropped on the Video editor as a clip ran a minute at most; it runs its own length.
- Pressing Play in the Video editor right after opening a video cut from a long recording read the recording's
  first 20 minutes of sound first, and a cut from later in it played silent.
- **A clip Windows can't read no longer becomes a black stretch in the video.** Joining stops and says what the
  clip is (a phone's HEVC, a web video's VP9) and what would read it.
- Jumping to the very end of a clip, or about in a broadcast (.ts) recording, showed the wrong picture or none.
- **A clip made of a video of yours can be longer than a minute.** Cutting three minutes out of a recording, or
  making a long video smaller, gave only its first minute.
- A video file the agent adds as a clip runs its own length unless told how long. It got five seconds, so a longer
  one lost its end and the agent went looking for the file's length.
- **Clips cut out of a long recording join quickly without ffmpeg.** Three short clips from a 20-minute recording
  took 40 seconds and 3 GB of memory to join; now 7 seconds and a fifth of the memory. **Stop** stops such a
  join at once, where it could take half a minute.

## [1.5.1] - 2026-11-17
### Changed
- **Auto's card in the chat says what it did and why, in full.** Its line reads "Picked claude-sonnet-5-5 at Medium
  for this message", and the helper's reason has lines of its own under it, where at the end of the line it was cut
  off after a few words. Its notes are named for the model they go to, and it reads "Picked in 1.3 s", not "Done".
- **The blob sits left of Stop** while a task runs, so **Stop** and **Send** are side by side.

## [1.5.0] - 2026-11-15
### Added
- **Brush** in the Image editor, beside **Area**: paint over the part of a picture you want redrawn, in any shape,
  stroke on stroke, and say what goes there. The slider beside it, or Ctrl and the mouse wheel, sets the brush's
  size; Ctrl+Z takes the last stroke back and Esc all of it. Until now a part was a box.
- **Rename**, **Delete** and **Show in folder** for pictures and sounds, on a right-click in the Image and Audio
  editors' lists (F2 renames too), and **Delete** and **Show in folder** for a single version on a right-click on
  its button. What you delete goes to the Recycle Bin. Until now this took finding the folder in Explorer.
- **Charts in Excel workbooks.** Ask for a spreadsheet with a chart, or for a chart in one you have, and the agent
  puts a real Excel chart on the sheet (bar, line, pie or area) that follows its cells, and changes or deletes a
  chart that is there ("make it a line chart"). Before, it could only fill cells, and a chart asked for made it go
  looking for Python or other programs to draw a picture of one.
- **Cell formatting in Excel workbooks.** The agent can make cells bold or italic, give them a background or text
  colour, centre them and put borders on them, and set or fit column widths, in your own workbook too. Asked for a
  yellow header row, it used to look for Python or rewrite the file's insides by hand.
- **Sorting, frozen rows, filters, merged cells, highlights and number formats in Excel workbooks.** The agent can
  insert and delete columns, give cells a dropdown of choices, sort a table by a column, keep its header row in view, put filter buttons on it, merge a title across it, show
  amounts in dollars or as percentages, and colour the rows that meet a rule ("over $3,000 in red") the way Excel's
  conditional formatting does, in your own workbook too. It used to rewrite the file's insides by hand or need
  Excel itself.
- **Page numbers, headers and footers in Word documents.** The agent can put page numbers at the bottom or top of
  every page ("Page 1 of 3" too) and text in the header or footer, left, centre or right, add a table of contents
  with the page each heading is on (with Office or LibreOffice on the PC), and make all of a document's headings,
  or a deck's slide titles, look a certain way at once. It used to rewrite the file's insides.
- **Joining and splitting PDFs.** The agent can join PDFs into one, take pages out of one, or put them in another
  order, by itself, and make a PDF of a Word document, a workbook or slides as they print (with Office or
  LibreOffice on the PC). It used to ask whether to download a program for it, or download one.
- **Pictures and comments in Word documents you have.** The agent can put a picture after a paragraph or a table, or
  at the end, and leave a comment in the margin on the words you name.
- **Formatting in Word documents and slides.** The agent can centre a title, change the size and colour of text,
  make it bold, italic or underlined, and shade the rows of a table, in a document or deck that is already there.
  It used to take the file apart and rewrite its insides by hand.
- **Adding, taking out, moving and copying slides** of a deck, your own too: "add slide after 2" with a title and
  points, "delete slide 3", "move slide 4 to the start", "duplicate slide 2". PowerPoint's sections and a slide's
  charts come along.
- **Charts in PowerPoint decks.** A deck the agent makes can have real charts (bar, line, pie, area) whose numbers
  you can change in PowerPoint with Edit Data. Asked for a slide with a chart, it used to put a table there, or go
  looking for other programs.
- The agent can add text at the end of a Word document without naming the paragraph it goes after.
- The agent can add and remove rows of a Word or PowerPoint table, and put text right after a table that ends a
  document or before one that starts it, keeping the formatting: it used to rewrite the file's XML through PowerShell.
- A series of key presses the agent makes can type text between them, such as Ctrl+A, the new name and Enter to
  rename something, in one step.
- A long message you send, such as a pasted log, shows its first 20 lines in the chat with **Show all**, rather than
  every line of it; all of it still goes to the model.
- **Audio editor** side panel, beside the Image and Video editors: your sounds with their versions, a big waveform
  to play and drag over, and Cut, Keep only, Fade in, Fade out, Louder and Quieter, each saved as a new version so
  the earlier ones stay. The agent can make the same edits, and redo a stretch with a new take.
- An MCP server can say what must be running for it to work (`needs` in `mcp.json`). The agent fills it in when
  it sets up a server that only works with its program open, and knows how to start that program in later tasks.
- **Plan bar** above the message box: for work of several steps the agent keeps a plan with the new
  `plan` tool, a point per step with one word, what the step does on hover, and the party blob walking
  from point to point. It shows when the agent waits for you and which step a failure stopped on. When its work
  ran ahead of the plan, the agent is asked once to bring it up to date as it finishes.
- While the agent has the mouse and keyboard, a tag on the yellow frame says **Pause/Break stops me**.
- The model dropdown has a search box when its models don't fit in the list, and a pin on each row that
  keeps your favourite models at the top.
- **Skip wait** on the card of a wait in progress ends it early, and so does **Shift+Pause/Break** from any
  window. The agent is told and carries on with its task.
- Each reply in a chat's saved file keeps its tokens: new, read from the prompt cache, written to it, and output.
- **System prompt** in Settings > Advanced: **View and edit** shows what Sloperator tells every model, and lets
  you change it. Words in braces, like `{date}` and `{screens}`, are filled in for each chat. **Reset to default**
  brings Sloperator's own back.
- Once the agent has answered, the task's tool calls and thinking fold under one card that says how long it
  worked, how many tool calls it made and which tools, and on Auto which model it used; **Show steps** unfolds
  them. Chats opened from History open folded.
- **Auto** is the first row of the model and effort dropdowns, each on its own, and both start on it. Before each message the
  helper model takes a short look at the task (reading files, never changing them) and picks the model
  and effort for it; a card in the chat says what it picked, why, and what it found, which the picked model
  gets with your message. Before moving up to a dearer model it asks: **Switch** or stay, Switch after 10 seconds.
  Each new chat starts on the daily driver, and every message gets the look, however short.
  Once a chat is under way it only moves up, whenever a task needs it: to a stronger model, or to more effort on the
  model it is on, the dearest one too. It never moves back down, as any change makes the model read the whole chat
  again at full price. After five minutes without a request the server no longer keeps the chat ready, so the next
  message is picked freely again: a cheaper model, or less effort, too. Auto never picks an effort below Medium.
- **Auto model** in Settings > Advanced: the helper, daily driver and complex task models Auto picks from, the newest
  Claude Haiku, Sonnet and Opus by default. Words find the newest model the server lists that fits them.
- Ask the agent to show you something in a side panel ("show it in the Web preview") and it opens that panel with
  the page, file or folder in it.

### Changed
- **A chat starts smaller.** What Sloperator tells the model before your first word (its own instructions and the
  descriptions of its tools) is about a tenth shorter, so every message costs a little less and leaves more room.
  How Word, Excel and PowerPoint files are changed is now told to the model the first time a chat touches one.
- The blob on the plan bar stands in for the point it is on, with no dot under it; on a finished plan it stands on
  the last point.
- The **Image editor** opens on your newest picture rather than on "Pick a picture", and the picture has the whole
  width: **Prompt metadata** is a button under it now, as in the File inspector, in place of a column that was
  always open beside it. The Audio editor opens on your newest sound too.
- **New picture** and **New sound** no longer make a second empty one when the one before isn't made yet.
- Pictures or sounds dropped on the Image or Audio editor are each one of their own, named as their file. Before,
  all of them became versions of a single "Untitled picture".
- Redrawing a part of a picture leaves the rest of it exactly as it was, pixel for pixel. Before, the whole picture
  came out very slightly changed with every redraw.
- Pictures and sounds are called by what they show ("A white lighthouse on a green cliff by the sea") rather than
  "Untitled picture 2": the name is read from the prompt they were made with. A folder you named yourself keeps
  its name.
- The **Image editor**'s versions show a small copy of each beside its number, so you see which is which without
  clicking through them. More versions than fit scroll with the mouse wheel.
- The **Audio editor**'s waveform has the whole width of the panel: the Edit buttons are a line under the sound,
  and **Prompt metadata** a button there, as in the Image editor, in place of a column beside it.
- A wait, build or download of more than 5 minutes no longer makes the next step pay for the whole chat again on
  servers with a prompt cache that lapses (Anthropic, and Claude through OpenRouter and the like): Sloperator has
  the server read the chat from its cache every 4.5 minutes while the agent's tool calls run, for up to half an
  hour, which costs a tenth of what writing it anew does. The chat says when it did.
- The line "The plan was left at step 2 of 4; asked the model where it stands: all done." folds with the task's
  steps rather than standing after the answer. It stays in sight when steps are still to do.
- When the agent answers with steps of its own plan still to do, such as the check of what it changed, Sloperator
  has it carry on with them rather than leave them to you. A question to you still ends its turn.
- The **plan bar** now shows for tasks of more than a step or two: tasks went by with no plan at all. Once the agent
  has started on a task with nothing on the bar, Sloperator asks it for a short, readable plan (a handful of steps,
  one word each) and to keep it moving; each move of the plan reminds it of the next, and the bar finishes when the
  agent ends on its last step. A question it answers after one look still gets no plan, nor does a task of one
  thing, such as a single spreadsheet or document.
- The agent closes only the windows it opened, rather than every window of that program, yours with unsaved work too:
  a command that would end a program by name is not run while you have windows of it open.
- The agent reads a PowerPoint table as rows, as it reads a Word table, rather than one cell a line.
- The agent edits Word, Excel, PowerPoint and PDF files with its own tools straight away, rather than first looking
  for Python or the program's MCP server.
- The agent makes and changes files with its file tools rather than shell commands, so the changes show in
  **File changes** and Undo can put them back.
- Command output reaches the agent without the spaces PowerShell pads table rows with, so listings cost fewer tokens.
- What Sloperator tells the agent with your message (what Auto found, a side panel pick, text you selected in the
  chat) now comes after your words, so the agent no longer takes your message for one of Sloperator's.
- The agent no longer answers Sloperator's notes to it, which you never see, as if you had written them.
- Web search results tell the agent that their snippets can be out of date, so it opens the page before it states a
  version, a date or a price.
- **Stop** appears left of the blob as a task starts, so **Send** and the blob stay where they are instead of moving
  left and back with every task.
- **Cost estimates**: pick a model's row in the table to see and type its prices, not only the model in use's. On Auto,
  the replies of the model that picks for each message can now be priced too.
- The agent knows what Sloperator's side panel shows and where the Image, Audio and Video editors keep their
  files, so "show it in the Web preview" or "edit my rain sound" no longer sends it searching.
- A new chat starts with about 2,600 fewer tokens: the video and ComfyUI tools' long how-tos moved into
  guides the agent reads the first time it uses them in a chat.
- When a task isn't straightforward, the agent shows its plan and asks whether it suits you before it
  starts. When you question something it answers first, and it looks at the result itself as its last
  step when its work may change how something looks.
- Before it works in a program, the agent first looks for the makers' official MCP server or command line
  and uses that rather than the mouse and keyboard, which costs far fewer tokens. If it isn't installed, the
  agent asks you in the chat first.
- **Auto pricing lookup** runs only after the agent's answer, once the chat has reached 50k tokens, so
  short chats don't pay for a lookup and a task isn't held up by one. It looks up every model the chat used, one
  after each answer, not only the model that answered: on Auto that takes in the helper model, whose looks were
  left out of the total.
- The **Auto** side panel opens the Terminal only for ssh, server, install, build and test commands, and
  for programs and scripts being run, no longer for commands that only look around or read files.
- The agent is asked to look things up far less often: never right after a command that worked, at most once for
  each of your messages after a try it says didn't give what was wanted, and not for errors a web page can't
  answer, such as a file that isn't there.
- **Going in circles** is only said when the same steps repeat three times in a row. Opening a menu again
  for another item, or zooming in on the same spot, no longer counts.
- `Get-Content` in the agent's commands reads UTF-8 by default. A file in the PC's old code page needs
  `-Encoding Default`.
- While you type in the message box during a task, the agent pauses altogether: no new request to the model
  and no tool call, not only its clicks and key presses. The message you send then is in its very next request.
- **File changes** shows modified files in yellow in its file list, as new ones are green and deleted
  ones red.
- **File changes** shows its diff in the Code editor's editor, in the Code editor's colours, read from the
  whole file so a line inside a long comment or docstring is coloured right. Select text as in the Code
  editor (drag, Shift+click, a double click, or the numbers for whole lines): the lines it touches are
  picked. Ctrl adds another selection or a line, and Ctrl+C copies the code.

### Fixed
- A reply the server's content filter stops ("Output blocked by content filtering policy") no longer ends the task:
  the agent is asked to give it another way and carries on. It happened to Claude Haiku as it wrote a long run of
  key presses.
- Deleting a picture's version in the Image editor while its small copy was still being drawn could fail on a busy
  PC: pictures are read into memory before they are drawn, and never keep their file from being deleted or moved.
- In a workbook of several sheets, the agent can no longer insert or delete rows without saying on which sheet: a row
  of the first sheet was deleted when another sheet's was meant.
- A chart in a workbook shows its cells as they are after the agent sorts or changes them. In the preview it kept
  the bars and numbers from before, until Excel opened the file.
- A chart of a table with a total row under it no longer draws the total as one more slice or bar, and a bar chart's
  scale starts at zero. A pie of four regions and their total showed the total as half the pie, and bars of close
  numbers looked many times apart.
- The agent can format and fit the columns of any sheet of a workbook, not only the first, however it names the
  sheet; asked to fit the columns of a workbook, it fits every sheet's.
- Asked to change or colour a slide's title whose words also start another line, the agent changes the title. It
  was told the words were there twice, and then either rewrote the file's insides or changed both places.
- Bullets the agent adds to a slide that had only a title and a chart or picture go beside it, as the slide's text.
  They were put into the title itself.
- A document the agent made and then changed can be written again by it. It was refused as "not one you wrote in
  this task", as if the file were yours.
- A slide the agent shows you, or looks at to check its work, is the whole slide. It was cut down to what was on
  it, which made things in the middle of a slide look pushed to one side.
- **F2** renames the picture or sound you picked in the Video editor. Its right-click menu showed the key beside
  Rename, but pressing it did nothing.
- In the Video editor, pointing at a card shows its whole name, which the card cuts short, and a picture of yours
  picked on a card is named beside the viewer rather than "Click a clip, frame or sound".
- Totals in a workbook that add up cells of another sheet show their values right away, in the preview and to the
  agent. Before, they were empty until Excel opened the file.
- **New picture** or **New sound** pressed while the agent was still making the one before put the next thing you
  asked for into that same picture, as its second version. It starts another one now.
- The brush's ring in the Image editor has a dark edge, so it shows on a bright sky or a white page too.
- A request the server doesn't allow from your network or country, such as Anthropic's "Request not allowed" while a
  VPN is off, no longer says only that the API key may be wrong, nor tells you Claude's server address when you are
  on it already. The title bar says **Access refused** rather than **Key refused**.
- The card over a finished task no longer counts the price lookup Sloperator runs after the answer as a tool call
  with a `side_task` chip: it says **price lookup**.
- The card of a click, move, drag, scroll or zoom the model sent without its coordinates no longer reads
  "Double-click at (, )".
- What the agent types right after its own click is no longer held back because you wrote to it, or clicked
  somewhere, before that click: it clicked and typed a second time.
- A plan left on its last step when the agent answered now shows as done, rather than as one it stopped short of.
- The agent is told that the picture of its work sits below its words, so it writes "the screenshot above" less
  often (Claude Haiku still does at times).
- The plan of a task you stopped no longer stays on the bar over whatever you ask next: it leaves with your next
  message, and comes back if that message has the agent go on with the task.
- The chat line about the plan says it was asked for only "if more than one thing is left to do", rather than
  promise a plan a small task then doesn't show.
- A script that fails on a file that isn't there no longer gets the agent sent to search the web when a line of
  its output above the error says something failed, such as a test run's "1 failed".
- The agent no longer tells you it is skipping the plan ("Only one thing is left, so I'll skip the plan").
- The agent can no longer start a second ComfyUI download, about 2 GB, into a stray `SloperatorData\tools` folder
  beside whatever it was working in, when the PC has ComfyUI already: it took the name of Sloperator's own tools
  folder for a place to install to.
- A follow-up such as "make it a bar chart instead of a table" is no longer taken as you saying the result is wrong,
  which sent the agent to search the web before going on.
- When the agent asks you to choose and ends on "Once you choose, I'll…" or "Let me know which…", it waits for your
  answer. It was told to carry on with its plan, and did part of the work before you had chosen.
- A question the agent ends on is no longer followed by "asked it to carry on" when a sentence comes after the
  question ("Do you want me to install it? Tell me which you prefer.").
- Shown one page of a document it made, the agent is told how many pages there are and to look at the others too,
  rather than leave them to you ("I didn't view slides 2-5").
- The **Auto** card gives the helper model's reason as the one sentence it is, without its second thoughts after it
  ("Hmm, but I'm changing my answer…"), and its notes are no longer cut short at a line such as "Model: …". When
  the helper picks itself, the card no longer says its notes go from that model to that model.
- A document the agent made no longer shows twice under its answer, its page as a picture and the same page again
  on the file's card: the card shows just the name.
- The chat line for a note Sloperator sends the agent about looking things up says what it asked and why, such as
  "The same error came up again; asked the model to look it up before trying again". It always read "Asked the
  model to look this up with web_search before its next try", also after a folder listing or a key press.
- `sloperator-cli` keeps each run's captures apart, so comparing with "capture 1" no longer takes another run's picture.
- The plan bar moves on when the agent names its step in quotes ("2"), as some models do, rather than staying put.
- Desktop tasks on the free model Sloperator starts with no longer end some 15 steps in on "input rejected by content
  safety screening": that is how it says it takes no more than 13 pictures, so the older screenshots are left out.
- The agent finds a window it names by its program too, such as File Explorer's, titled only by its folder, and finds
  Edge's by "Microsoft Edge", which its title spells with an invisible character.
- On **Auto**, the File inspector shows a document again once the agent changes it, rather than the version it had
  read before.
- Esc closes Settings and the System prompt window without saving, as Cancel does.
- In Settings, Tab and Shift+Tab go round the whole dialog: Shift+Tab from the first box stayed on it, and Tab
  from **Save** skipped back to the page's last button.
- Tab moves through the window left to right, Model before Effort and the address before **Servers**, Settings'
  fields before Cancel and Save, a side panel's buttons as they show, and no longer stops on the title bar's Close,
  Maximize and Minimize.
- A key the agent presses that needs Shift on your keyboard, such as `*` or `+`, is pressed with it: `*` came out
  as an 8, so Calculator never multiplied.
- A command that prints without end no longer makes Sloperator use more and more memory: the **Terminal** keeps its
  first 100,000 lines and its last 2,000.
- A table the agent writes in a workbook, Word document, PDF or slide without its `|---|` line still gets a header row,
  bold and kept in sight, when its first row is words over rows of numbers, such as a budget's months.
- `sloperator-cli --help` prints its options, and a misspelt option is said, rather than sent to the model as a task.
- **File changes** no longer lists changes made before the agent began, and not committed, under Committed as
  taken out, nor a file git doesn't track as deleted there.
- The agent no longer tells you to reload a page in **Web preview** after changing it: it is told the panel reloads
  the page by itself as its files change.
- An agent trying to capture Sloperator's own side panel is told it can't see it, rather than that no such window
  is open.
- Auto's card shows the file it is reading by name, as other cards do, rather than a whole path that cut its own line.
- Auto's notes to the agent no longer say what it didn't open, or repeat what the chat already says.
- The API key's tooltip names the SloperatorData folder it is saved in, not the old Data folder.
- The agent no longer waits for a change to a screen that already changed (a window that had opened), which could
  keep a task waiting until you skipped it.
- A message sent while the server can't be reached says so, rather than asking you to enter the address that is there.
- The **Terminal** panel no longer shows a table's rows a blank line apart when Wrap is on.
- Saving **MCP servers** text that isn't valid JSON shows why in plain words, with the line and character, and scrolls
  the message into sight.
- **History** and **Cost estimates** name a chat that starts with a long path by the path's last folder or file, so
  the rows tell apart.
- After the context is compacted, the chat says how big the context is now, not a size that read as the handoff note's.
- A request the server turns down says why in plain words, rather than showing the server's raw JSON.
- Undoing a message no longer lists Auto's look, the plan or a side panel opened among what couldn't be undone.
- Work in a folder a repository's .gitignore leaves out (a scratch folder, another project kept there) no longer has the agent
  told to index the whole repository and read its notes.
- "Worked for" no longer counts the time a call waited for your OK.
- Screen readers name every text box, dropdown and slider, such as the server address, API key, message box and
  **Tool call approval**, rather than calling them "edit" or "combo box".
- A workbook the agent writes or edits shows its totals and other plain formulas in the File inspector and Windows' preview,
  rather than empty cells or old totals until Excel opens it.
- When a program the agent runs isn't installed, it is told so, and to ask you before installing, rather than that
  names change between versions.
- The agent is no longer told it is going in circles when it clicks or presses the same thing on purpose and the
  screen moves on each time, such as a counter's button or Down through a list.
- A click whose effect shows a little way off, such as a counter above the button, is no longer reported to the agent
  as a miss.
- A chat opened from **History** shows how full its context is in the top bar at once, as it did when you left it,
  and measures it by the server's own count rather than an estimate, so the context is compacted at the right time.
- In a narrow chat, a folded card's title wraps before the model Auto picked, not inside its name or before its effort.
- **Web preview** shows a page that sets no background of its own on white, as a browser does, rather than its
  black text on the panel's dark grey.
- A model that OpenRouter's provider turns down no longer blames your API key: the message says what the provider
  said, such as the model not being available in your region.
- **File changes** says it lists the files the agent writes or edits, not what its commands change: a file a command
  deleted never showed, under a line that promised every change.
- The Image editor no longer says "The version shown says nothing of how it was made" before a picture is picked.
- A model named in plain words no longer takes a size for its version: "gpt" on OpenRouter found gpt-oss-120b, read as
  version 120, rather than the newest GPT.
- Wait and key cards write their seconds as the rest of the chat does, "Wait 60 s" rather than "Wait 60s".
- **Send** brings the chat to its end, as Enter does: the message you sent was out of sight when you had scrolled
  up to read.
- A long model name in the model dropdown ends in … when it doesn't fit, rather than cut in the middle of a letter.
- Claude through OpenRouter, Kilo and other gateways no longer stops at the 21st screenshot on very wide
  screens: screenshots now fit the size the server takes, and the task carries on.
- A server that speaks Anthropic's own format is recognised by its answers, whatever its address.
- The model you picked stays picked when you switch to a server that writes its name differently, such as
  `anthropic/claude-sonnet-5-5` on proxyapi.ru and `anthropic/claude-sonnet-5.5` on OpenRouter. Sloperator no
  longer says the server doesn't offer it until you pick it again.
- On OpenRouter, the model you picked is used again (Claude Haiku 5.5 was swapped for Sonnet 5.5 "[1m]"), and
  messages no longer fail with "Invalid Anthropic Messages API request".
- **Stop** always takes a click, even while the agent has the mouse and keyboard: clicks on Sloperator's
  own windows are never locked, your mouse stays free while the agent only presses keys, and it waits
  5 seconds instead of one before it takes the pointer from Sloperator's window.
- A command that cuts a program's output short with `select -first` no longer comes back as failed.
- The first line a command printed is no longer taken for its error when the command ends with an exit code.
- An MCP server with a tool schema from an older JSON Schema draft, or with a slip in it, no longer
  breaks the chat on any provider: every request used to fail, with "JSON schema is invalid" on
  Anthropic, on Continue too.

## [1.4.0] - 2026-11-04
### Added
- The chat's cost in the top bar, after the context's use: what OpenRouter and Kilo say each reply
  cost, always used where the server says it; otherwise an estimate marked "~" from prices you type
  for the model. Hover it for the tokens behind it. It counts the whole chat, across context resets,
  and is saved with it.
- **Cost estimates** in the Side panel dropdown: the chat's total and, model by model, its replies,
  tokens (new, read from the cache, written to it, out) and cost, with where each cost comes from and
  how much of the prompt the cache served; the prices of the model in use (input, cached input, cache
  write and output per million tokens, in any currency), typed right there or filled in by **Look up
  prices**, which asks the agent in the chat to find them on the web; and what all your chats cost
  together, with the five most expensive.
- **Auto pricing lookup** in Settings > Advanced, on by default: when the server doesn't report what
  replies cost and the model has no prices, they are looked up on the web and kept with the new
  `set_api_pricing` tool, once per model, as soon as a reply shows the server gives no cost. The lookup
  is a side task, so it stays out of the chat and the agent's answer stays its last word.
- **side_task** tool: the agent can hand a job (summarize a folder or a script, look something up) to
  itself in a conversation of its own, whose steps stay out of the chat's context. The chat waits for it.
  Nothing comes back unless the agent enables output. Its card shows the prompt under Input, and an
  Output only when output is on.
- Asked to think harder or less, the agent sets the effort in the top bar itself (low to max), for
  your next message on, as the effort dropdown would.
- The paperclip next to the box attaches folders too: it opens a menu with Files… and Folders….

### Changed
- The Side panel dropdown keeps one width whatever it shows, as wide as it is under Auto, so the
  chat's top bar no longer shifts when you pick another panel.
- Waiting is two tools for the agent: `wait` waits a set time, as for a build or a download, with
  no screenshot unless it asks for one; `wait_until_change` waits until the screen changes and
  then shows it.
- Sloperator's folder next to the exe is called `SloperatorData` instead of `Data`, so it is clear
  whose it is. An existing `Data` folder is renamed on the first start, with your chats and settings.
- With no model picked, Sloperator now uses the cheapest of the strongest models the server offers,
  by the scores and prices the server reports where it does (OpenRouter): Claude Sonnet 5.5 there
  rather than Qwen3.8 27B. The model's tooltip shows its score and prices.
- The built-in agent benchmark scores now include closed models such as Claude, GPT, Gemini and
  Grok, for servers that report no scores of their own.
- Asked to switch models, the agent understands plain names such as "opus 5.5" or just "haiku", and
  picks the newest or strongest one when several fit.
- The agent's model_server tool is now three: list_models, switch_model and set_effort, each with
  only the settings it needs.
- The note telling the agent it's time to look things up comes far less often: file edits no longer
  count as tries, only commands, scripts and jobs, and it comes once every four such runs without a
  search rather than on every one after eight.
- The agent is told that all of your request is the task: it no longer stops partway because the work
  has taken long, and when you say how the result can be tested (a test suite, a VM), it runs that test.
- Auto pricing lookup and **Look up prices** keep a model's long-prompt prices where its maker charges
  more for long prompts (Claude Haiku 5.5 above 100k tokens), so the cost shown isn't too low.
- With no model picked, Sloperator prefers Claude models: where the server offers one that sees the
  screen and calls tools, it picks the cheapest of the strongest Claude models (Sonnet 5.5 on
  OpenRouter), also on Kilo with a key, instead of Kilo's free model.
- On a server that offers Claude but reports no scores, such as Anthropic's API, Kilo with a key or a
  proxy, Sloperator now picks the newest Sonnet rather than Opus, at half the price.

### Fixed
- Selecting text at the end of the chat no longer makes the chat jump up, and back down when you
  click away: the chat stays put while the "Selected in the chat" card is over the box.
- OpenRouter's half-price ":batch" models, which can't hold a chat, are no longer in the model list.
- Long runs with many screenshots on proxyapi.ru no longer stop with "Insufficient balance" while
  the account has money: its check before each request counts pictures far above their price, so
  on that refusal the screenshots before the latest are left out and the step is sent again.
- A chat's cost no longer bills cache tokens at the input price when a model has no cache prices: it
  leaves them out, shows "+" after the amount and says "Cache prices missing". Auto pricing lookup now
  fills in cache prices for a model that uses its cache.
- A chat's cost no longer turns into "Not known" for good when models are priced in different
  currencies or one has no prices: the cost shows only spending in the last used currency, also in
  the all-chats list, with "+" while a model has no prices.
- A model whose server says to use its Responses API (/v1/responses) now goes there, thinking and
  tools both: proxyapi.ru's openai/gpt-6-sol failed every chat on its first message.
- The effort dropdown no longer goes by the model's name: a model list that says nothing offers
  every level, and the server's refusal of one narrows them to what it takes (Effort was greyed
  out for proxyapi.ru's openai/gpt-6-sol).
- A click on a file in File changes no longer freezes the window for seconds with Wrap on: the diff
  goes straight to the file.

## [1.3.0] - 2026-11-01
### Added
- **Auto** in the Side panel dropdown, after None, and picked in every window: no panel until the agent
  does something one shows, then the panel for what it is doing opens as it does it (the window widens
  once, and the panel then stays open). Terminal for the commands it runs, Web preview for a web
  page it writes (and the scripts beside it), the File inspector for a picture, document or sound it
  makes, the Code editor for a code or text file it writes new (lit as it is written), File changes for
  a file that was already there (what it took out beside what it put in), the Video editor for a video, the Image editor
  for a new version of a picture. Calls with no panel (clicks, screenshots, reading) leave it as it is,
  and so does something you picked in the panel until you send it. Going from one panel to another
  never resizes the window. Under Auto every panel follows the agent, its Watch on and greyed; your
  Watch setting comes back when you pick a panel yourself. The dropdown says which panel Auto shows,
  as "Auto (Terminal)". The panel's × closes it and Auto stays on, opening one again for the agent's next
  work. Pick another panel, or open a file in one, to keep that one.
- **Terminal** in the Side panel dropdown: the commands the agent runs, on this PC and over SSH, listed
  as they run with where they ran, their exit code and how long they took, and the one you pick shown
  whole as it prints, every line of it (the agent itself reads only the start and end of a long output).
  **Wrap** wraps long lines; **Watch** shows the newest command as it starts. Select lines to ask about
  them. A chat opened again from History shows its commands.
- **Image editor** in the Side panel dropdown, beside Video editor: your pictures, each with its
  versions (a redo is a new version and the earlier ones stay), the one you pick shown big with how it was
  made. **New picture** starts one: say in the chat what it shows. **Make again** makes a new version. Click
  a picture or a version to ask about it; drag a box over a part of it and say what to change, and the
  agent redraws only that part. ComfyUI gets a new built-in workflow for it, sloperator/redraw_area.
- Video editor's timeline shows the time under the pointer on its ruler, and a grey line where the
  video ends, with its length.
- **Web preview** in the Side panel dropdown: a web page or web game the agent is building, running
  beside the chat in Microsoft's WebView2, served from its folder as a web server would (ES modules and
  fetch work). Open one with Open file, by dropping it on the panel, or with **Open in Web preview** on
  an HTML file's right-click menu. **Watch** opens the page the agent writes and reloads it as files in
  its folder change; Reload does it by hand. The page's script errors are listed under it: select some
  to ask about them. **Area** freezes the page to drag over a part of it, which goes into the message
  as a picture. Without WebView2 (possible on Windows 10) the panel says where to get it.
- **Code editor** in the Side panel dropdown: a folder's files in a tree and the file you click open
  beside it, with line numbers and highlighting, to read and edit (Ctrl+S saves). It shows the folder
  you open in it (Open folder, or drop one on it), kept with the chat, else the project the agent
  changed files in. **Wrap** and **Watch**, as in File changes: long lines wrap, and the file the
  agent edits opens at the lines it changed, lit a moment. **Open in Code editor** on a file's
  right-click menu opens a text file there. A bar under the code shows its language, encoding and line
  breaks: another language picked is kept for that kind of file, and other line breaks or another
  encoding convert the whole file (encodings on Save); otherwise the editor keeps them as they are.
  Ctrl+wheel or the zoom buttons in that bar zoom the code's text, Ctrl+0 puts it back. Beside Save,
  Discard throws away edits not saved. Lines you select go into the message box, so you can ask about
  them.
- Settings → Advanced → Updates shows which version of Sloperator is running, beside **Check for
  updates**, with what the last check found after it ("Version 1.3.0 · Up to date").
- The agent shows you pictures of what it made: a window, a part of one or of the screen, or a page
  of a document, at full resolution, under its final reply with a caption, one for each thing it
  shows. Click one to see it full size.
- The agent can put pictures side by side to compare them (before and after, light and dark, a few
  options), labelled in your language. It can show a picture file it made the same way.
- Right-click any file (a card in the chat, a file in a message, the full-screen viewer, File changes,
  the Video editor) for **Open in Inspector**, which shows it in the File inspector panel.
- SVG files show as pictures: in the chat, full screen, and in File inspector, where they stay sharp
  however far you zoom and **Code** shows their source to select lines of. The agent sees what an SVG
  draws when it reads one, and writes design mockups as SVG files, so you see a mockup right in the
  chat. Pictures an SVG links on the web aren't fetched. Sloperator.exe is about 1.5 MB bigger.
- The agent keeps notes in a project's `AGENTS.md`: when it learns something the next task there
  would need (how to build or test it, what failed and what worked, a choice you made), it adds a
  line under "Notes" at the end, makes the file if there is none, and says so in its reply. It reads
  the whole file when it starts on the project (before, only its first lines), `CLAUDE.md` too.
- Text selected in the chat goes with your next message, so the model knows what you mean: while it
  is selected, its card shows over the box. It stays selected while you type; click elsewhere in the
  chat or press Esc to let it go.
- Rust highlighting in the Code editor.
- The command-line runner says how much of each prompt the server read from its cache.
- A thin yellow frame round the screen shows the agent has the mouse and keyboard, from its first click
  or key press until the task ends.
- A series of key presses can wait between steps and keep a key down while others are pressed, so the
  agent can walk, jump and walk on in a game in one go.
- Before/after pictures of documents: the agent can show a page of a PDF, Word, Excel or PowerPoint
  file before and after its change, drawn by Office or LibreOffice without opening a window.
- The File inspector shows the pages of a Word, Excel or PowerPoint file when Windows has no previewer
  for it, drawn by Office or LibreOffice. With neither, **Get LibreOffice** fetches it (free, a 360 MB
  download) into Sloperator's tools folder; nothing is installed.

### Changed
- A tool call's card says what it does on one line, with files and folders by their names ("Read
  hello.py" in place of the whole path over three lines); the whole line is in its tooltip.
- A tool call's card says how long it took without the time it began ("Done in 8 ms"); the time is
  in its tooltip.
- With a side panel open, the title bar's text stays over the chat, and the panel's name is in the
  title bar over the panel.
- Video generator is called **Video editor**, in the Side panel dropdown and wherever Sloperator names it.
- A picture picked in a side panel (an area marked in File inspector, Web preview or Image editor)
  shows itself on its card over the message box and in the sent message, in place of a file icon.
- The server's status (the coloured dot, Connected and how much context is used) moved from the top
  bar into the window's title bar, which reads Sloperator, the status, then the chat's title.
- Settings → Safety: the dropdown for when Sloperator asks before acting is labelled
  **Tool call approval** (it read "Ask me first", next to choices like "Never ask").
- Video editor looks like the other side panels: how the piece shown was made sits in a column
  beside the viewer that is always there, so the picture no longer jumps with every pick; play and the
  playhead's time sit beside the timeline's seconds, the zoom (− / % / +) and the status line in a bar
  under the timeline; the viewer's play buttons and the clips' edges are grey rather than yellow; Make the
  video, + Sound line, Use this version and the zoom buttons stay in place and are greyed, with a tip
  saying why, when they can't be used.
- Video editor's **Make the video** is a grey button like the others in its bar, no longer lit
  yellow all the time.
- The zoom buttons under the File inspector, Code editor and Video editor stay in place as you
  zoom, and the Code editor's language, encoding and line-break buttons keep their size when a file
  opens. Greyed, those three look like the other greyed buttons, and the Code editor's greyed buttons
  say why in their tips. The Code editor panel's narrowest width is a little wider so they all fit.
- Settings opens on what Sloperator should always know, at the top of General; Updates comes first
  in Advanced.
- File changes shows Wrap and Watch even before any file has changed, so its bar no longer shifts
  when the agent makes its first change.
- File changes always shows Stage, Unstage and Discard over the diff, greyed while they have nothing
  to act on (no change yet, or files outside git, whose tooltip says so), instead of hiding them.
- File inspector's bar always shows **Area** and **Text**, at its left before the file's name, greyed for
  a file they don't apply to (the tooltip says why), so its buttons no longer come and go from one file
  to the next. Area works on every file, pictures, videos, sounds and PDFs too. Text, in place of
  Code (an SVG's source), shows a file's text to select: an SVG's or a Markdown file's source, a CSV
  as written, the text of a Word, PowerPoint, Excel or PDF file or a web page.
- File inspector's Prompt is now **Prompt metadata**. It and the zoom buttons sit in a bar under the
  file, as in the Code editor, instead of floating over the file's corner. They are there for every
  file, greyed (the tooltip says why) for one that doesn't zoom or carry prompts.
- File inspector's folder button reads **Open file**, as the Code editor's reads Open folder.
- History shows the trash button on every chat; for one open in another window it is greyed, and
  its tooltip says to close the chat there first.
- Settings → General → Text recognition always has **Add a language**, also once Windows reads one,
  so you can add more.
- Sloperator runs on Avalonia 12 and SkiaSharp 4 (both the latest): buttons and rows sized by their
  text are up to a pixel tighter, an empty field's hint keeps its grey under the pointer and while
  typed in, and pictures the window shrinks come out a shade smoother. Sloperator.exe is about 1 MB
  bigger.
- The start screen's first card is plainer: Pause/Break stops Sloperator "at any time, in any
  window", and you correct it by sending prompts during a task.
- The start screen's cards keep one size, the one they have in the narrowest window, centred in a
  wider one: they no longer grow and shrink as the window is resized.
- The × that closes a side panel is read out as "Close the panel" by screen readers (it said "Close
  the tool").
- The agent waits until you have left the mouse and keyboard alone for a second before each click or
  key press, and locks them for the moment it acts, so your mouse can't move its click and your keys
  can't land in its typing. Pause/Break still stops it and gives them back at once.
- When you clicked or typed while the agent was thinking, it looks at the screen again before acting on
  what you may have changed: before any key press, and before a click where the screen changed around it.
- Long typing and a series of key presses stop when you press a key or click during them.
- Sloperator's messages about the model server name LM Studio or Ollama only where it is sure which
  one it is: the note about a reply cut off at the server's length limit and the notes about a too
  small context or a server with no models say "the server".

### Fixed
- A PowerShell command that fails no longer shows Sloperator's own setup lines in its error, and the
  error's line numbers are the command's own.
- In the File inspector, a sound's playhead moves while it plays again, and playing a stretch you
  picked stops at its end. Animations (GIF, WebP, APNG) play there again too.
- A sound plays from exactly where you start it: an MP3 started up to half a second off and a FLAC
  up to a tenth of a second late, in the File inspector and the chat's players.
- Claude's thinking shows again through servers that turn down one of Sloperator's request fields by
  name (proxyapi.ru refuses `chat_template_kwargs`): only that field is left out now, so the effort
  and the earlier thinking still go. The field stays out until Sloperator is closed, so a new
  message isn't turned down again first.
- Through proxyapi.ru, Claude keeps its earlier thinking from step to step: it goes back as the
  server sent it (signed `thinking_blocks`), as it already did through OpenRouter. Before, the
  server left it out of the prompt.
- Claude through OpenRouter, proxyapi.ru and other OpenAI-format servers costs several times less on
  long tasks: each step reads the earlier ones from the server's prompt cache instead of paying for the
  whole conversation again.
- A click holds the mouse button down for 50 ms: games that read the mouse once a frame could miss it.
- NVIDIA's Instant Replay (ShadowPlay) no longer turns off while the agent works. Sloperator still
  leaves its own windows out of the agent's screenshots, in a way recorders don't take for protected video.
- Replies are no longer cut short by a server's own small default limit (proxyapi.ru gave Claude
  about 4k tokens): every request asks for as long a reply as the context leaves, up to 64k, and less
  where the model's list or the server says it takes less.
- The agent can change cells of a Word table by the rows it read (such as `| North | 140 |`), which
  it was refused before.
- A tool call that gives an argument twice (Claude through proxyapi.ru once wrote `"append"` twice) no
  longer ends the task with "An item with the same key has already been added".
- The File inspector says why it doesn't preview a file downloaded from the internet (Windows' previewers
  refuse such files), and **Preview anyway** shows it; the file stays marked as downloaded.
- Claude through proxyapi.ru no longer writes "[System: Empty message content sanitised to satisfy
  protocol]" in its replies: a reply cut off before it said anything isn't sent back, and one that only
  called tools goes back with no text rather than an empty one.
- After the agent clicks through Sloperator's window to the app behind it, the window comes back on top
  instead of staying behind every other window.

### Removed
- The blob logo is gone from the window's title bar; the title starts where it was. The taskbar
  and Alt+Tab keep the icon.
- File changes no longer opens by itself when the agent first changes a file, which widened the
  window in the middle of a task; pick it in the Side panel dropdown to see the changes. Its setting
  under Settings → General is gone too.

## [1.2.0] - 2026-10-31
### Added
- The agent can find text on the screen with Windows' own text recognition, so it finds a label, a
  link or a value in a big table or a page of text in one step instead of zooming around for it.
  **Use text recognition** under Settings → General (on by default) turns it on or off, and shows the
  languages Windows reads; where there is none, **Add a language** opens Windows' language settings.
  Without one, Sloperator offers to install it for your language above the message box (Windows asks
  you to allow it): you can install it, skip it for now (it's offered again next time), or turn text
  recognition off.
- Sloperator updates itself: it checks GitHub for a new version once an hour, across starts too
  (never during a task), downloads it beside itself, and a line under the top bar says **Sloperator
  1.3.0 is ready**, with **Restart** and **What's new**. Restart opens the new version with the same
  chats; closing Sloperator instead puts it in place for the next start. In a folder Sloperator can't
  write to (Program Files) the line says the new version is out, with a link to download it.
- **Check for updates** and **Check automatically** (on by default) under Settings → Advanced → Updates. Off,
  Sloperator never contacts GitHub by itself.
- A signed Sloperator only installs an update signed by the same publisher; one that isn't is
  deleted and not downloaded again, and Settings → Advanced → Updates says it couldn't be verified.
- Releases are built by GitHub Actions and signed through SignPath, so Windows shows Sloperator's
  publisher instead of an unknown app once the signature has built up trust.
- Right-click any picture in Sloperator for **Copy image**, and any other file (a video, a sound, a
  document) for **Copy file**: in the chat, the full-screen viewer, the File inspector, the Video
  generator and File changes.
- Right-click a message of yours in the chat for **Undo message and everything below**: it and every
  later line leave the chat and the saved chat, the files the agent wrote or edited from then on go back
  to how they were, and the message goes back into the box. What commands, copies and clicks in other
  programs changed isn't undone; the chat says which of those ran.
- **Enable screenshots** and **Enable keyboard and mouse control** under Settings → General →
  Safety. With screenshots off the agent doesn't look at the screen, and can't use the mouse and
  keyboard either; with control off it looks but doesn't click or type.
- **Servers** next to the server address lists every server that answered, with its API key and model:
  pick one to switch to it, or remove it with its trash button.
- Ask the agent to connect another model ("use my LM Studio", an API address and key, a model's
  name) and it switches Sloperator's server, key and model itself, once the server answers; your next
  message goes to the new model.
- **Notify me when done** under Settings → General → Notifications (off by default): a Windows
  notification with the chat's title when a task is done, stops on an error or waits for your OK,
  unless you are looking at its window. Click it to bring that window to the front.

### Changed
- New lines on the start screen's cards: "I can see screen, use keyboard and mouse." (Use any
  app), "Word, Excel, PDF, etc. No Office needed." (Documents), "I can reply for you in any chat
  app." (Chat for you) and "I can keep going for hours if needed." (Long jobs).
- The History and Servers lists open under their button's right edge and grow to the left.
- The File inspector in the Side panel menu says "Look inside any file" (it said "Any file from the
  chat", but it opens any file).
- In the Video generator, a clip nothing is said of yet says "Say in the chat what happens in it.",
  and a new sound what to pick, instead of "Nothing said yet."
- A sound line's volume in the Video generator moves in steps of 5%.
- Settings has two tabs: **General** (side panel, notifications, safety, what Sloperator should
  always know, text recognition) and **Advanced** (screenshot size, MCP servers, updates).
- The title bar is Sloperator's own dark one, in the chat windows and Settings, instead of Windows'
  grey bar on Windows 10. It drags, snaps, maximizes on a double-click and opens the window menu on
  a right-click or Alt+Space as before; on Windows 11 the maximize button still shows snap layouts.
- The title bar's buttons say what they do when you hold the mouse on them (by the pointer, as
  every other tooltip and Windows' own buttons do), a thin line runs along the window's top on
  Windows 10 as on its other sides, and windows are as tall inside as they were under Windows'
  title bar, your own saved size too.
- Every button, dropdown and text field keeps its words the same distance from its left edge, as the
  Servers button does; buttons are a little wider.
- Before clicking a named button, menu, tab, link or setting, the agent looks it up with text
  recognition, so its first click lands more often.
- On the start screen the scrollbar runs down to the chat box, as it does in a chat, instead of
  stopping above "What should I do on your computer?".
- The chat box's hint reads "Type a task, paste a screenshot or drop files (Shift+Enter: new line)",
  and while a run goes on "Tell me something while I work (I pause while you type)": no "Enter to
  send" and no "…", so it keeps to one line in the narrowest window, beside the logo in a chat too.
  File changes' help line is shorter: "Pick lines or files to ask about them, stage or discard them."
- The line under "What should I do on your computer?" follows Settings and the model: it says when
  screenshots or keyboard and mouse control are off, or when the model can't see the screen.
- The start screen's cards have a little more room left and right of their keys and icons.
- The File inspector's bar says how it is used while no file is open.
- **Screenshot size** under Settings → Advanced replaces the width × height box: **Up to 720p tall**,
  **Up to 1080p tall** (the default) or **Native**. Screenshots keep your screen's width and shape and are
  only scaled down when the screen is taller, so ultrawide screens keep their detail.
- Shorter texts throughout: the start screen, tooltips, server status lines, Settings, the Video
  generator and the File inspector say the same in fewer words, and tooltips that only repeated a
  button's name are gone.
- On the start screen, "What should I do on your computer?" sits right over the chat box and stays in
  view, with the cards scrolling above it. In a very short window it makes room for a long message.
- The start screen is tidier: each card says what it does in one line, in smaller text, so the cards
  are shorter, with a bigger icon centred beside the name and that line; the Pause/Break card has one
  line on the key and one on correcting and asking first;
  the Ctrl V and New window lines say a little more; under the heading, "I may use your keyboard and
  mouse when needed."
- A new look in neutral greys: a darker background, filled buttons, fields darker than the window,
  rounder cards and controls, softer diff colours, and every title bar dark. Nothing moved: every
  control is where it was and as big. The thoughts over a reply have a header of their own and
  larger text.
- Every model clicks in pixels of the screenshot. Qwen 3 and later, Gemma 4 and Nemotron no longer get
  a 0-1000 grid: told the screenshot's size, Qwen clicks as well in pixels.
- Claude through OpenRouter (and any server whose model list says it takes reasoning) gets the effort
  picked in the top bar, so its thinking shows in the chat; the thinking goes back with each reply, so
  Claude keeps it across tool calls.
- After a click that changed nothing on screen, the agent is told to zoom in and click again, and to
  stop only when the zoom shows the thing was already selected, so it corrects more of its misses.
  If it ends its answer right after such a click anyway, it is asked once to check the click first.
- File changes lists each file on one compact line, its name and its counts, so a long list fits;
  whether it was modified or renamed shows in its tooltip.
- The model list is read from the server again each time its dropdown opens, so a model loaded there
  meanwhile shows up. The wider model box, the shorter effort dropdown ("Medium" rather than "Medium
  effort") and a context box as wide as its size make the top bar tidier.
- The model list is sorted by name, and a list wider than its dropdown opens from the dropdown's left
  edge instead of sticking out on the left. **Servers** looks like the dropdowns around it.
- **Toolkit** is now called **Side panel**, in the top bar and in Settings, and its left arrow sits
  beside it, outside the button.
- In the chat, the screen a click, a wait or another action left is folded under **Screenshot**, as
  a call's output is; a screenshot the agent took to look stays open.
- A shell command's card says **Run a command** and, in a few words, what the command does, with the
  whole command shown under it in a code box instead of in the title.
- The single-file Sloperator.exe is 25 MB instead of 31.8: its native libraries are packed with
  Brotli, PDF pages are drawn by Windows' own PDF renderer instead of PDFium, and the window is drawn
  with OpenGL instead of Direct3D.
- One look everywhere: every button, dropdown and text box is the same height in the chat, Settings
  and every side panel (small buttons in cards and players share one smaller size), the top bars of
  the chat and of each panel are alike and line up, field labels are the same grey, and spacing is
  even throughout.
- **History** and **Servers** open the same kind of list as the dropdowns, and right-click menus have
  rows as tall as a dropdown's.
- The Video generator's menu says **Show in folder**, as everywhere else.

### Fixed
- The Side panel list is as wide as its longest line, with no empty space on the right of it.
- On the start screen, the mouse wheel over the logo, "What should I do on your computer?" and the
  line under it (or the offer of text recognition) scrolls the cards, as it does over them.
- The server's status in the top bar was cut short ("Conne…", or the dot and "…" beside a long Side
  panel name such as Video generator). Now it says the whole word, or shows the dot alone where the
  word doesn't fit, its tooltip saying it.
- On the start screen, the top edge of a row of cards peeked out as a thin line over the logo in a
  window of the default size.
- A newer Sloperator started from the folder of one still closing could fail with "Access to the path
  'libHarfBuzzSharp.dll' is denied".
- Code in a reply's line (`like this`) was much smaller than the words around it (11 beside 14);
  it is the same size now, in a table too.
- Selecting part of a reply redrew the selected words in the code font a size larger, and the rest of
  the line moved along as the selection grew; selected words now keep their own font, size and weight.
- Every dropdown's word (**Side panel**, the model, the effort, the ones in Settings) sat a pixel low at
  100% scaling, under the buttons' beside it; it is in the middle now. Also level now: the context size
  in its box, the words typed in the message box (and its hint) with Send's, the arrow beside **Side
  panel** with its word at 125%, **File…** and **Generate** on the Video generator's cards, and the
  labels in Settings with their dropdowns.
- The app icon has a soft shadow, so the yellow blob keeps a clear edge on a light taskbar.
- The app icon was blurry on the taskbar at 125% scaling and had a pale ring inside its edge; it is
  now crisp at every size Windows uses.
- The blob on the start screen is sharp: it was a large picture shrunk down, with soft edges.
- A text box (the prompt, the server address, the API key, the context size, the boxes in Settings)
  kept the focus and its caret after a click on empty space, a panel or a label; a click anywhere away
  from it now takes the focus off it.
- The Video generator's videos menu opened where the mouse was, over "Frame size"; it hangs under its
  button now. A second click on the video's name closes its menu, and Rename's box covers the name
  rather than the window's title bar.
- Text sat 1-2 px over the middle of dropdowns (the model, the effort), buttons, dropdown rows, the
  lines of File changes and the tool's name on a card; it is in the middle now.
- With the chat narrow, the server address box covered the "Server" label beside it.
- The **Side panel** dropdown went dark under the pointer while the buttons beside it lit up, and
  **Stop** lost its red; both now change as the buttons around them do.
- Settings' scrollbar sat inside the page rather than at the window's edge.
- **Area**, **Prompt** and the API key's eye were filled grey beside outlined buttons; they are
  outlined as the others until pressed in.
- Undoing a message from before a context reset kept only the messages before it: the handoff note
  went too, and the model had no record of the work done. The note now stays, with a word that later
  messages were undone.
- A Compact context that was stopped or failed offered Continue, which took up the previous task
  instead; and compacting took Continue off a stopped task, which now gets it back.
- `type_text` on keyboard layouts with dead keys (US-International, German, French…): a quote, caret
  or accent waited for the next letter and joined it (`"a` came out as `ä`).
- Asked to switch back to a saved server without its key, the agent's model_server now uses the key
  saved for it.
- Undoing a message in a long chat whose oldest lines were no longer shown could take more from the
  model than was undone, when an older message had the same words ("continue"). Messages are now
  found by an id of their own.

### Removed
- The ↻ button next to the model: opening the model dropdown does what it did.
- "in development" beside the **Toolkit** dropdown.

## [1.1.0] - 2026-10-29
### Added
- The agent can zoom in on part of the screen: a sharp, enlarged picture of it with rulers in
  screenshot coordinates, to aim at small things such as a list's rows or a toolbar's buttons.
- Saved chats keep the pictures the model was shown (screenshots, zoomed crops) in a folder beside
  the chat, `Data/chats/<chat id>/`. Opening a chat again gives the model its pictures back, also
  after copying the chat and its folder to another computer.
- The blob beside **Send** dances while a prompt runs, and goes back to the still logo when it ends.
  It shows once a chat has started; the start screen keeps its own logo. It dances on the beat of
  120 BPM music.
- File changes opens by itself the first time the agent changes a file in a chat, unless another tool
  is open. Closed, it stays closed in that chat. Turn it off under Settings → Toolkit.
- File changes in a git repository lists the files in **Committed**, **Staged** and **Unstaged**
  foldouts.
- **Stage**, **Unstage** and **Discard** over the File changes diff act on the picked lines, or the
  selected file when none is picked; click a "Lines" divider to pick its block, a file's name to pick all of it.
  Discard puts unstaged changes back as staged, and files outside git as before the agent's changes; a
  file the agent made goes to the Recycle Bin.
- **Max screenshot size** under Settings → Advanced: screenshots are scaled down to fit it, so a 4K
  screen uses a quarter of the context. 2560 × 1080 by default; clicks still land on the real screen.
- **Wrap** in the File changes bar wraps long lines inside the panel instead of running them off
  its edge. On by default, and remembered.
- **Watch** in the File changes bar follows the agent: as it changes a file, the panel goes to the
  lines it changed and lights them up a moment. It stays on while you scroll or pick lines, and the
  agent's next change brings you back to it. On by default, and remembered.
- Video generator takes videos as references: File… on a reference card and dropping a video copy it
  into References as a video card you can play. Ask in the chat for a clip that moves as it does, one
  that goes on from where it ends, or frames in its look.
- Every clip in Video generator shows its start and end frames at its ends: click one to pick it, or,
  not made yet, File… or Generate on it. They left the clip's right-click menu.
- In File inspector, drag a box over a PDF page, a picture or a video frame to ask about that area:
  it goes into your message as "Area on page 2", and the model gets a picture of it with where it is.
  **Area** in the panel's bar freezes a text or an Office file's preview to drag over it too.
- File inspector zooms pictures, video frames and PDF pages: the wheel (Ctrl+wheel on a PDF), the
  − and + buttons, and a right or middle drag to pan.
- Video in File inspector is a plain player that steps one frame back or on (the buttons, or Left and
  Right) and says which frame shows and when.
- Sound in File inspector is a waveform you zoom into and click or scrub to set the playhead, with the
  time to the thousandth. Drag over it to ask about a stretch: it goes into your message as
  "0.80-1.45 s", and the model gets the times, how it sounds there and a picture of it.
- Animations (GIF, WebP, APNG) in File inspector step frame by frame like video, and an area of a frame
  can be asked about.
- 3D models in File inspector turn with a left drag, zoom with the wheel, move with a right drag, and
  have Front, Right, Back, Left and Top views; **Area** marks a part of the view to ask about.
- File inspector shows any other file as hex; select bytes to ask about them.
- The folder button in File inspector's bar opens a file from your PC in it.
- FBX 3D models open in the chat and in File inspector, their animations playing there frame by
  frame, and the agent's `read_file` shows them, an animation at four times too.
- "in development" beside the **Toolkit** dropdown: its tools are still being built.
- With Video generator open and nothing picked in it, the video itself shows over the chat's box, as a
  pick does: what you type is about the whole video.
- **File changes** in the **Toolkit** dropdown: every file the agent changes in the chat (writes, edits, and
  what its commands change) on the left of the chat, each beside its diff, updated as it works and kept
  with the chat. Lines you click go into your message, so you can ask about them or have them changed.
- In File changes, a click away from the lines (or Esc) unpicks them and takes them off your message.
- In File changes, right-click a file for **Show in folder**.
- In File changes, drag over lines to pick them all; past the panel's edge the diff scrolls along.
- With a toolkit panel open, what goes with your message from it always shows as a card over the
  chat's box, and in the sent message as its attachments do. In File changes, with no lines picked,
  that is the file selected in its list.
- The agent's `diff` tool: it looks through what changed in a repository, or between two files or
  folders, instead of reading whole files again.
- Code blocks in replies and Markdown previews show in a box of their own, with their language and a
  **Copy** button.
- **File inspector** in the **Toolkit** dropdown: a file from the chat shown whole on the left of
  the chat. Markdown is formatted as replies are, .csv as a table, text and code as they are, and
  pictures, video and sound as in the chat, PDF pages drawn by Sloperator itself (with PDFium, Chrome's
  PDF engine); Word, Excel, PowerPoint and web pages show as in Explorer's preview pane.
- With File inspector open, the file shows over the chat's box, and text you select in it goes into
  your message as where it is (lines, or cells of a table), so you can ask about that part. A click
  elsewhere in the panel, or Esc, lets go of it.
- **Inspect** on every file in the chat opens it in File inspector, in place of **Open**, which the
  full-screen viewer no longer has either.
- Documents in the chat (Markdown, tables, text and code, PDF, Word, Excel, PowerPoint, web pages)
  show a small preview on their card, as big as a picture pasted into a message: a PDF's first
  page, the picture an Office file keeps of itself, or the start of the text. Click it to see the
  file full screen, as pictures and videos open, with the arrow keys going on to the chat's other
  files.
- Markdown files (.md) get a card like other documents, under the reply that names them and under
  write_file when the agent writes one.
- `Data\errors.log`: every error Sloperator shows (in the chat, in the banner under the top bar, in
  Video generator, or when it can't start), with the details behind it, to read after the chat or the
  window is gone.
- Folder index: before it works on a project or a big folder, Sloperator indexes it by itself, as
  Cursor does: what kind of project it is, its README, its folders and what its main files define,
  and a search that finds where anything is by names or by what the code does, with every line that
  has a name it asks for. Indexes are kept in `Data\index` and bring themselves up to date on every use.
- Several Sloperator windows at once: **New window** at the top, or starting Sloperator again, opens
  another window with a chat and an agent of its own, a step down and to the
  right of the one in front. The windows take turns with the mouse and keyboard, stay out of each
  other's screenshots, all pause while you type in any of them, and one Pause/Break stops them all.
  A chat open in one window brings that window forward when picked in another's History, and what
  Settings saves applies to every window; each keeps its own model.
- Video generator: pick it in the **Toolkit** dropdown at the top left, and it opens on the left of the
  chat, the window growing to that side: a viewer, and the video on one timeline you drag sideways,
  where all of it is worked on: References (pictures), the video clips and the sound lines.
  Right-click a row to create a card, clip or sound there: **File…** copies a file of yours in,
  **Generate** has Sloperator make it; dropping files on the timeline copies them in too. Click
  anything there and it goes into the chat's box; say what to make or change and Sloperator writes
  the prompts, picks the models, makes it with ComfyUI and looks at it, in the chat, where you watch
  and can stop it. Earlier versions are kept, and **Use this version** puts one back. Or ask for a
  video in the chat.
- In Video generator each sound line has a dashed **+** after its last sound. The new sound offers
  **File…**, **Foley** (the sounds of what the clips under it show, made from them with MMAudio in
  ComfyUI) and **Music** (a song).
- Each sound line in Video generator has a volume slider under its name, kept with the video and
  heard when you play it and in the joined video.
- A video is its folder, with two folders in it: References (your pictures and sounds, copied in, and
  the images Sloperator generates for frames to be made from) and Generated (each clip's frames and
  file, the songs), and the joined video. Every file has a `.json` of its name beside it saying what
  it is and how it was made (`s1.json` for `s1.mp4`), and the ComfyUI workflow that made it, which
  opens in ComfyUI as it is.
- Videos get sound lines, as a video editor has sound tracks: add as many as you need, lay your sounds and songs
  Sloperator makes (about a minute long, the best of three, judged by SongEval) on them, drag each to
  where it starts or to another sound line, and trim it at either end. Spoken lines are in one cloned
  voice with lip sync, and fresh looks at every shot, cut and the whole video catch
  broken bodies, frozen or jumping action, a camera that moves when it shouldn't and a change of
  style, and make the pieces again.
- Measured movement in short clips (which way the camera and what is in the picture moved, and how
  far) for every look the agent takes at a video.
- A guide to writing video prompts that LTX follows, given with LTX workflows, and a first frame
  made by an image model for every video.
- Look-ups: a question or doubt the model goes on with about how something is done, a try it or
  you call wrong, and an error it was told to look up and went past each get a note to search the
  web; ten minutes or eight tries with nothing looked up make it time to look.
- Claude through Anthropic's own API: type `api.anthropic.com` (or just `claude`) and an API key.
  Prompt caching, thinking kept between steps, Claude Opus 5.5 unless another is picked, with its
  whole 1M context on Auto.
- An effort dropdown next to the model, medium unless picked, for models whose server says they
  take one.
- Messages sent while Sloperator works wait above the box until the model reads them: × takes one
  back, and **Interrupt the model** (or Ctrl+Enter) has it read at once.
- A full-screen viewer for the pictures and videos in the chat and in Video generator, with the others
  an arrow key away. Videos in the chat play by themselves, muted, while they are on screen.
- **Prompt** under a picture made with ComfyUI or AUTOMATIC1111 shows the prompts and settings it
  was made with, read back from the file.
- Links in the chat open in the browser.
- The window's title names its chat.
- A sysadmin benchmark ticket that moves a live game API's database from SQLite to PostgreSQL while
  players keep writing to it.
- This changelog.
- Video generator's videos are in a menu on the video's name at the top: open another, start a new one, or
  rename or delete this one (to the Recycle Bin). On the timeline, right-click a card, clip or sound
  to rename or delete it, or to see an earlier version of it.
- A × at the top right of Video generator, File changes and File inspector closes the tool.
- A slim line in the chat when Sloperator sends the model a note: that it is going in circles, should
  look something up on the web, or should index the project first.

### Changed
- Every Toolkit panel (File changes, File inspector, Video generator) opens at the same width.
- **Prompt** has moved to the File inspector panel: press **Inspect** on a picture, animation, video,
  sound or 3D model, then **Prompt** in the panel's top bar to see the prompts and settings it was made
  with under it. The chat's previews and the full-screen viewer no longer have a Prompt button.
- **Toolkit** is the first section in Settings, above Safety.
- Sloperator's notes to the model come as a message of their own after the tool results, and the model
  is told they come from Sloperator: Claude took one inside a screenshot's result for an injected
  instruction and ignored it.
- A toolkit panel puts a card over the box, and tells the model about itself, only once you pick
  something in it. File changes no longer selects a file by itself (Watch included). Its file list selects as
  Sourcetree's does: click one, Ctrl+click to add or take off, Shift+click a run. Selected files go in your
  message, a second click on the only one takes it out. A file whose lines you pick turns grey and goes
  as those lines, and yellow and whole again when they are let go. The whole-video
  and whole-document cards are gone.
- The File changes diff shows one line number instead of two, the old one greyed out on removed lines,
  with + or - right after it. The numbers take only as much room as the file's longest one, so the code
  starts much further left.
- Each block of changes in the File changes diff starts with a slim "Lines 96-104" divider instead of
  git's `@@ -96,8 +96,9 @@` line. Clicking it still picks the block.
- The +3 and -2 counts in File changes (the file list, each file's header and the summary at the top)
  show added lines in green and removed lines in red.
- Clicks go exactly where the agent aims. The fresh look that aimed every click again, in a request of
  its own, is gone: it re-guessed from one picture without what the agent knew, and moved DeepSeek's
  well-aimed clicks a row off or into another panel. The agent zooms in instead when it isn't sure.
- On Auto, Sloperator takes a server that doesn't say how large its context is to have 1M tokens (it
  was 100k), and uses all of a hosted service's 1M, Kilo's and OpenRouter's too (it used 100k of it).
- When a server refuses a conversation as too long without naming a smaller size (Kilo names 1M,
  and counts more than the model does), the context is made a quarter smaller than where it broke, so
  the run doesn't run into the same refusal again.
- The ring where the agent clicks is bigger, in the accent yellow with a dark outline, and widens
  out over 3 seconds instead of just over one.
- A reply without tool calls ends the task: Sloperator no longer sends "Continue with the task" after
  a reply that only looks unfinished, nor a note after thinking that went in circles, nor Claude a
  "Continue." in your name. A reply the server's length limit cut off is still told so and goes on.
- The app has a new name, Sloperator: the exe is `Sloperator.exe`, and `SLOPERATOR_HOME` sets the
  portable root.
- A new icon: a yellow blob in place of the grey box, in the taskbar, the windows and the exe.
- The accent colour is the blob's yellow in place of amber: buttons, icons, links, the message box's
  border, sliders, check boxes and toggles, with dark ticks and icons on it.
- Tables in replies are real tables: a grid with a header row, in the chat's font, each cell
  wrapping inside its own column. One too wide for the chat scrolls sideways.
- Replies read as they would on GitHub: headings by their size, list items whose lines wrap under
  their own text, task boxes, quotes with a bar (nested ones and lists in them too), rules across,
  code blocks indented in their list item, `~~struck~~`, `__bold__`, `_italic_`, bold inside italics,
  `<https://…>` links, `<br>` and `<b>`-style HTML, pictures as links, footnotes and `> [!NOTE]` boxes.
- A drag over a reply selects across its paragraphs, list items, tables and code, and Ctrl+C copies all of it.
- Asked for code, commands or facts that change (versions, prices, news), the agent looks them up
  on the web before it answers, rather than writing them from memory.
- Every dropdown's arrow (Toolkit, History, Model, Effort) is the same solid triangle, and so is the
  Toolkit's arrow to the left.
- Every scrollbar (the chat, panels, lists, previews) always shows in full, with its arrows,
  instead of a thin line that grows under the pointer.
- The context slider goes up to 1M.
- The second Sloperator name and logo under the title bar made way for the Toolkit dropdown.
- The first-run hint for Ctrl+V is reworded.
- What the agent just changed stays lit in File changes longer: 4 seconds, then a 2 second fade.

### Removed
- **Show in folder** in the full-screen viewer.

### Fixed
- On a screen scaled above 100%, a click, double-click or drag could land short of where the agent
  aimed, towards the top left: the pointer and the screenshots now always agree.
- A saved Claude chat keeps Claude's thinking, so opened again it goes on with it.
- A broken glTF whose nodes loop back on themselves opens at once instead of after a pause.
- Typing works in Blender's text fields: the agent types by pressing the keys, as a person does,
  where before Blender dropped every character it typed.
- The click and key log no longer feeds the app being worked in a stream of mouse moves while it
  shows: with the pointer still, a text box got 17 a second as the agent typed into it.
- A server that takes only so many pictures in one request (munito takes 8) no longer ends a long run
  with "too many image inputs": the screenshots before the latest are left out and the run goes on.
  A request too large for the server (Kilo takes 20 MB) does the same, rather than resetting the
  context.
- Text on the yellow accent is readable again: the picked file in File changes, picked rows in
  lists and dropdowns, selected text, and the Thoughts header, which had gone near black.
- When File changes opens by itself on the agent's first change, that change lights up too.
- A message sent during a run no longer brings a second, unasked-for answer at the end of the run,
  after the model has already answered it.
- File changes no longer lists files other programs write while a command runs, such as your
  `.claude.json`: it lists only the files the model writes or edits with its file tools, not what
  its commands change.
- File changes no longer lists the agent's own notes in Sloperator's scratch folder, or other files in
  Sloperator's Data folder.
- Text with a link in it shows the text cursor, as all other chat text does; it showed the arrow.
- A table whose alignment line has single dashes (`|:-:|`) is read as a table, in the chat and in
  documents written from Markdown.
- A long message you send shows all its lines in the chat: the last one, often after an empty line,
  could be cut off under the bubble's edge (the model always got the whole text). Long notices too.
- A message keeps the indentation of its first line (pasted code, a list) when sent.
- With two monitors, a new message (Continue too) clicks on the screen the last screenshot showed:
  it clicked on the main screen with the other one's positions.
- The model tests what it set up for an AI app by asking that app, instead of leaving the test to you
  and stopping, and a check it planned before a context reset isn't dropped as optional after it.
- With the model server off, a message says it can't reach it after about 4 seconds instead of 16.
- With a video of yours picked on Video generator's References row, "this video" in your message
  means that video: asked for a clip that goes on from where it ends, the model went on from the
  last clip instead.
- In the joined video, a sound whose start you cut (its left edge dragged) starts where it sits on
  its sound line. It played from the video's start.
- A song made with Music on a new sound shows in Video generator's viewer once it is made, instead
  of the empty new sound still asking for its style.
- A clip made with a workflow that can take its length from the prompt (an LTX duration head
  switch) is as long as the clip says: the switch is turned off. It had been left on, and a 4 s clip
  came out 2 s.
- A clip made with New clip (or Create) in Video generator is saved at once: on a video just opened
  it stayed only in the panel and was gone the next time, and its frames could show a picture a
  deleted clip left behind.
- Video generator says when the joined video is older than a clip or sound in it (one made again, or
  a version put back): "all made, not joined since", until you join it again.
- The scrollbar under Video generator's timeline drags again: its thumb follows the mouse instead
  of the timeline sliding on its own.
- With a tool open and little room for the chat, the server's status dot no longer draws over **History**.
- Picking a tool in the **Toolkit** dropdown, or None, changes the window in one go: no more frame
  of the chat at the wrong width, an empty or black panel, or the list still open over it.
- A reply that asks you something ends the turn, even when it says what the agent will do after your
  answer: Sloperator no longer tells it to "Continue with the task", which made it ask you again.
- The `Sloperator.exe` and `sloperator-cli.exe` that `dotnet build` makes run on a PC without .NET installed,
  instead of asking for the .NET Desktop Runtime.
- A picture Sloperator was reading when a program started no longer stays locked until that program
  ends: it can be deleted or replaced at once.
- Selecting text in the chat starts wherever the drag does: beside a short line, between lines or
  letters, just left of or above a reply or code block, and in the padding of your messages, not only
  on a letter.
- A message sent with LM Studio at `localhost` no longer waits about 4 seconds before LM Studio
  starts loading the model, and each later connection to it no longer waits 2 seconds.
- ComfyUI templates no longer leave an Edge button on the taskbar where Edge isn't allowed to run
  headless: the copy Edge hands over to has its window hidden too.
- With Video generator or File changes open, the window can no longer be made so narrow that the chat is
  squeezed to a few letters across: the panel gives way first, then the window stops. Video generator
  also keeps the window tall enough for its viewer, and a long video name is cut short at the top.
- Video generator: a file dropped on a new card or sound becomes it, which is marked while you drag over
  it; a copied file can be renamed. A line over the timeline says what right-click and dropping do,
  and the viewer names the video and says it is selected instead of "Whole video".
- Picking Video generator widens the window to the left in one smooth step: the chat no longer jumps
  sideways and back, and the new part of the window isn't black while the panel appears.
- In Video generator, a picture you give for a reference (pasted, attached or dropped) is kept exactly as
  it is, in References, and the references are made from all of it: Sloperator cut one
  pose out of a character lineup and showed the cut-out as your picture.
- A task whose last step the server failed a few times before answering no longer looks as if it
  ended on that error: the lines about the tries come before the answer, not after it.
- A click of the agent's that lands on a dialog of Sloperator's goes to what is behind it, as one on
  the chat window always did; keys meant for another program no longer land in it.
- Links whose address holds parentheses (Wikipedia's) open whole, and an address followed by
  Chinese or Japanese punctuation no longer takes it in.
- Making a shot, the song or the video again no longer fails with "the process cannot access the
  file" while the one before plays in the chat.
- A frame made from a picture of another shape (a square picture of a character) comes out the
  video's size with all of the picture in it, and a reference keeps its own shape: both were cut to
  the video's frame, and the character's head went with it.
- A video's camera is said to hold still only when that was measured: a pan there and back, or a
  plain night sky, no longer reads as a still camera.
- Look-ups: a search the model means to make after mentioning the screen is made; the words between
  two quoted names aren't searched; a request that is all research no longer gets told to ask the
  installed version.
- Claude through OpenRouter or Kilo no longer gets thinking turned on by the effort, which broke
  its tool calls.
- A Claude request bigger than the account's input tokens a minute no longer waits for ever: the
  context gets smaller.
- A chat whose window was closed while Sloperator worked says so when opened again, with Continue.
- A ComfyUI Sloperator started is no longer closed at the end of a task while another Sloperator (the
  command line) may be between two of its jobs.
- The sysadmin migration ticket finds backups written under /var/lib and /var/local too.
- The note to index a project no longer comes back with every message of a chat that indexed it.
- Messages sent while a task starts up are no longer stuck above the box, or sent on without the
  first one, when the start fails; a chat left for another while Sloperator works says it stopped,
  with Continue, when opened again, a task that has just ended keeps its end when another chat is
  opened at once, and a message still waiting when its window closes is kept in the chat.
- Several windows: once a click is held back because another window's agent changed the screen,
  the rest of that step's clicks and keys are held back too, instead of typing into the other
  window's program, and a window's next task looks again first when another window acted meanwhile;
  saving Settings in one window no longer undoes what another window saved while the dialog was
  open; closing a window right after picking another chat no longer marks that chat stopped; a
  window closed while its MCP servers restarted no longer leaves them running.
- Video generator: Continue sends a message the model never had whole, with the video it was about; chats
  begun with Video generator open are named after the video and what was picked too, not "Make it." alone;
  a change made by hand while Sloperator changes the video in the chat no longer writes over Sloperator's
  change, nor is a shot's length being dragged lost to it; a shot added after one was deleted no
  longer brings back the deleted shot's clip; a video named again keeps its joined video; a version isn't
  put back while Sloperator makes a piece of the video; two new videos started in two windows at once no
  longer share a folder; a piece of the video open is no longer shown as being made when the chat
  makes another video's.
- A piece asked for in Video generator is made again when its look finds something wrong, up to
  twice, as before it ran in the chat; the storyboard guide comes back after the context starts
  afresh; a stopped shot of several tries no longer keeps a copy of its clip as one more version; a
  video the model names without a full path goes into `Data\videos`, not your home folder; a second
  video laid out in the same task without a path no longer replaces the first; a remake that fails
  or is stopped leaves the piece with its settings and look; a clip asked for while several were
  being made is made with its own seed; a speaking shot's version keeps its line.
- A ComfyUI that Sloperator started, with nothing left to do, is closed when Sloperator closes, also
  when its window was closed in the middle of a task.
- Folder index: projects in OneDrive folders are indexed (only their top folder was), files kept
  online only aren't downloaded, linked files are read as the files they point to, a search that
  finds nothing says what the index doesn't search, big workbooks are read one at a time, and an
  index file damaged on disk is built again.
- Sloperator.exe and the MCP servers it starts say the version released, not 0.1.0.
- Claude: MCP tools whose argument schema is a union work; a long task no longer stops on more than
  100 pictures in a request; a reply cut off mid-thought no longer breaks the next request; older
  Claude models point accurately on 4:3 and 5:4 screens.
- A chat video whose file was deleted no longer restarts over and over, and opening the full-screen
  viewer no longer freezes on a chat that names files on a share that is off.
- Videos: a failed remake no longer leaves a piece looking made; remaking the song keeps the lines'
  voice and doesn't redo a song that still covers the video; restoring a version restores all of its
  settings; long titles and names like "Con" work; the video tool no longer writes over changes made
  in Video generator during a long job. A frame changed to be taken from where a shot ends
  is no longer dropped back to its old prompt while the shot still ends on it.

## [1.0.0] - 2026-10-19
The first release.

### Added
- A single portable `Sloperator.exe` that installs nothing and keeps its settings, chats and
  downloads in a `Data` folder next to it.
- Desktop control: the model sees the screen and uses the mouse and keyboard in any program, on
  every monitor. Every click is aimed by a fresh look at the screen, a click that changed nothing is
  said so, and models that point on a 0-1000 grid (Qwen3 and later, Gemma 4) use it.
- Clicks with keys held, held keys, drags, scrolling, sequences of key presses and waiting for the
  screen to change.
- Any OpenAI-compatible model server: LM Studio, llama.cpp, Ollama, vLLM, OpenRouter and other
  online APIs. Sloperator picks the strongest model the server offers by its agent benchmark score,
  and starts on Kilo's free models, which need no account or key.
- The server, API key, model and context size in the bar at the top, with how full the context is.
- Long jobs: the context starts afresh with a handoff note when it fills, dropped requests are sent
  again, and a server that can't be reached or fails is waited for.
- Pause/Break stops Sloperator from any window, Continue carries on after a stop, and messages typed
  while it works correct it; it holds off the mouse and keyboard while you type.
- A log of the agent's inputs in a corner of the screen, left out of its screenshots.
- History: every chat is saved from its first message and can be carried on. Replies are shown as
  Markdown, and every line says when it happened and how long it took.
- Files and screenshots dropped on the window or pasted with Ctrl+V go with a message;
  right-click → Copy on a picture in the chat.
- Documents: reading and writing Word, Excel, PowerPoint and PDF files without Office.
- Pictures, video, sound and 3D models with ComfyUI, using the one on the PC or installing it,
  finding and downloading models with their makers' settings, and previews in the chat.
- Servers over SSH: the ssh tool, copying files both ways, and checks of the config files it writes.
- Web search and page reading, portable helper programs fetched for files nothing on the PC opens,
  and reminders that pop up.
- MCP servers in Settings, and the agent setting up the ones a job needs.
- Chatting for you in chat apps, saying it's an assistant when asked.
- "Ask me first" in Settings for approving each step, and a crash log.
- A command-line runner, and benchmarks: desktop tasks, 2048 and Unity 2048, clicks, a sysadmin
  lab, a chat stand-in lab and ComfyUI requests.

[unreleased]: https://github.com/forcepusher/Sloperator/compare/1.6.2...HEAD
[1.6.2]: https://github.com/forcepusher/Sloperator/compare/1.6.1...1.6.2
[1.6.1]: https://github.com/forcepusher/Sloperator/compare/1.6.0...1.6.1
[1.6.0]: https://github.com/forcepusher/Sloperator/compare/1.5.1...1.6.0
[1.5.1]: https://github.com/forcepusher/Sloperator/compare/1.5.0...1.5.1
[1.5.0]: https://github.com/forcepusher/Sloperator/compare/1.4.0...1.5.0
[1.4.0]: https://github.com/forcepusher/Sloperator/compare/1.3.0...1.4.0
[1.3.0]: https://github.com/forcepusher/Sloperator/compare/1.2.0...1.3.0
[1.2.0]: https://github.com/forcepusher/Sloperator/compare/1.1.0...1.2.0
[1.1.0]: https://github.com/forcepusher/Sloperator/compare/1.0.0...1.1.0
[1.0.0]: https://github.com/forcepusher/Sloperator/releases/tag/1.0.0
