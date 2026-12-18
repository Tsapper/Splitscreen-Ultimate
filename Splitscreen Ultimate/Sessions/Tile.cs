namespace Splitscreen_Ultimate.Sessions;

public readonly record struct PixelTile(int Left, int Top, int Width, int Height);

public readonly record struct Tile(int Row, int Column, int Rows, int Columns)
{
    public PixelTile InPixels(int width, int height)
    {
        // Both neighbors use the same rounded edge when the surface has an odd pixel count.
        static int Edge(int cell, int extent) => cell == 1 ? (extent + 1) / 2 : cell == 2 ? extent : 0;
        int left = Edge(Column, width);
        int top = Edge(Row, height);
        return new PixelTile(left, top, Edge(Column + Columns, width) - left, Edge(Row + Rows, height) - top);
    }
}
