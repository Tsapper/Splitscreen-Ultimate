package tsapper.simple_controller_support.client.compat.navigation;

public enum ScreenDirection {
    UP(ScreenAxis.VERTICAL, false), DOWN(ScreenAxis.VERTICAL, true),
    LEFT(ScreenAxis.HORIZONTAL, false), RIGHT(ScreenAxis.HORIZONTAL, true);

    private final ScreenAxis axis;
    private final boolean positive;
    ScreenDirection(ScreenAxis axis, boolean positive) {
        this.axis = axis;
        this.positive = positive;
    }
    public ScreenAxis getAxis() { return axis; }
    public boolean isPositive() { return positive; }
}
