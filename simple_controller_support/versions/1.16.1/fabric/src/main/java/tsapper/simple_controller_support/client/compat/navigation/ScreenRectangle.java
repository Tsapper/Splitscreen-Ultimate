package tsapper.simple_controller_support.client.compat.navigation;

public record ScreenRectangle(int left, int top, int width, int height) {
    public int right() { return left + width; }
    public int bottom() { return top + height; }
    public boolean containsPoint(int x, int y) {
        return x >= left && x < right() && y >= top && y < bottom();
    }
    public ScreenRectangle intersection(ScreenRectangle other) {
        int x = Math.max(left, other.left);
        int y = Math.max(top, other.top);
        int w = Math.min(right(), other.right()) - x;
        int h = Math.min(bottom(), other.bottom()) - y;
        return w > 0 && h > 0 ? new ScreenRectangle(x, y, w, h) : null;
    }
}
