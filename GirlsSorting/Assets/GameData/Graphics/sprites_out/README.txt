RUNWAY SPRITES - sliced set
===========================
gameplay/        37 sprites: 9 stars x 4 poses (idle, drag, walkout, celebrate) + covered_idle
extras_ending/   4 sprites: Goldie with her cape, for the photo-shoot ending
sprites.json     canvas size, pivot, and each figure's rectangle and source
contact_sheet.png  all gameplay sprites on the dark stage, with the baseline and centre marks

Every PNG
- is 500 x 680 px, RGBA, transparent background
- has the feet on the same line: 12 px above the bottom edge
- has the body centred on the middle column (x = 250)
- keeps the artist's original scale (no star was resized; only the covered model was scaled to the stars' average height)

Unity import (same settings for all files)
- Texture Type: Sprite (2D and UI), Sprite Mode: Single
- Pivot: Custom, X 0.5, Y 0.01765  (the point between the feet)
- Pixels Per Unit: 100 (any value works, but use one value for all)
- Mesh Type: Tight; Filter: Bilinear; Compression: none or high quality
- Alpha Is Transparency: on
- Pack the gameplay folder into one Sprite Atlas to cut draw calls.
Swapping poses on one SpriteRenderer needs no position offset: the pivot is identical in every file.
