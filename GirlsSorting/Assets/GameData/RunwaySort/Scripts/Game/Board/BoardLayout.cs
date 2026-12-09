using UnityEngine;

namespace RunwaySort
{
    /// <summary>Sorting orders, all on the Default layer. World sprites, particles and UI canvases share this scale.</summary>
    public static class SortOrder
    {
        public const int Backdrop = -100;
        public const int Carpet = 0;
        public const int Door = 6;
        public const int Highlight = 12;
        public const int Shadow = 20;
        public const int Models = 100;
        public const int Lock = 400;
        public const int Dragged = 1000;
        public const int WorldVfx = 1500;
        public const int Pointer = 2500;
        public const int HudCanvas = 3000;
        public const int PhotoShootCanvas = 4000;
        public const int OverlayVfx = 4500;
        public const int PopupCanvas = 5000;
        public const int FlashCanvas = 6000;
        public const int BannerCanvas = 7000;
    }

    /// <summary>Sizes and positions of the board for one ramp count and line length.</summary>
    public struct BoardMetrics
    {
        public int columns;
        public int capacity;
        /// <summary>Distance between ramp centers.</summary>
        public float pitch;
        public float rampWidth;
        public float doorHeight;
        public float modelScale;
        public float modelHeight;
        /// <summary>From the top of the carpet down to the feet of the model nearest the door.</summary>
        public float slotStart;
        public float slotSpacing;
        public float carpetLength;
        /// <summary>World y of the top of the carpet, which is the ramp's origin; the door stands on it.</summary>
        public float originY;
        public float centerX;

        public float RampX(int slot, int rampCount)
        {
            return centerX + (slot - (rampCount - 1) * 0.5f) * pitch;
        }

        /// <summary>Feet position of the model at <paramref name="index"/>, relative to the ramp origin.</summary>
        public Vector3 SlotLocal(int index)
        {
            return new Vector3(0f, -(slotStart + index * slotSpacing), 0f);
        }
    }

    public static class BoardLayout
    {
        // Size of the painted figure inside the 500x680 sprite at 100 pixels per unit. Each cast of girls has its own
        // (chibi cast: 327 x 600 px idle); GameManager sets it from the palette in play before the board is built.
        public static float FigureWidth = 3.27f;
        public static float FigureHeight = 6.0f;

        public static void UseFigure(DressPalette palette)
        {
            FigureWidth = palette.figureWidth;
            FigureHeight = palette.figureHeight;
        }

        // A model's head just overlaps the bottom of the door (the door, and its color, stay readable), and the
        // carpet runs a little past the last pair of feet.
        const float HeadRoom = 0.92f;
        const float FootRoom = 0.12f;

        /// <summary>
        /// Fits <paramref name="columns"/> ramps of <paramref name="capacity"/> models into the board rectangle.
        /// Width decides the model size; if the lines are then too tall, the gap between models tightens first and
        /// only after that do the models shrink. The carpet is exactly as long as the line it can hold, so a full
        /// ramp reads as full.
        /// </summary>
        public static BoardMetrics Compute(Rect board, int columns, int capacity, GameConfig config)
        {
            columns = Mathf.Max(1, columns);
            capacity = Mathf.Max(1, capacity);

            var m = new BoardMetrics { columns = columns, capacity = capacity, centerX = board.center.x };
            m.pitch = Mathf.Min(board.width / columns, config.maxPitch);
            m.rampWidth = m.pitch * config.rampWidthRatio;
            m.doorHeight = Mathf.Clamp(m.rampWidth * 1.3f, 1.1f, 2.5f); // the curtained top of the column (UI 2.0)

            float scale = m.rampWidth * config.modelWidthRatio / FigureWidth;
            float height = FigureHeight * scale;
            float available = Mathf.Max(1f, board.height - m.doorHeight);
            int gaps = capacity - 1;

            float spacing = config.preferredSpacing;
            if (gaps > 0)
            {
                spacing = (available - height * (HeadRoom + FootRoom)) / (gaps * height);
                if (spacing < config.minSpacing)
                {
                    spacing = config.minSpacing;
                    scale = available / (FigureHeight * (HeadRoom + FootRoom + gaps * spacing));
                    height = FigureHeight * scale;
                }
                spacing = Mathf.Min(spacing, config.preferredSpacing);
            }
            else if (height * (HeadRoom + FootRoom) > available)
            {
                scale = available / (FigureHeight * (HeadRoom + FootRoom));
                height = FigureHeight * scale;
            }

            m.modelScale = scale;
            m.modelHeight = height;
            m.slotStart = height * HeadRoom;
            m.slotSpacing = height * spacing;
            m.carpetLength = m.slotStart + gaps * m.slotSpacing + height * FootRoom;

            float total = m.doorHeight + m.carpetLength;
            float top = board.yMax - Mathf.Max(0f, board.height - total) * 0.5f;
            m.originY = top - m.doorHeight;
            return m;
        }
    }
}
