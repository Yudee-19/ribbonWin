namespace RibbonWin.Core.Ui;

public enum ReadinessState { Ready, WindowsSwipesOn, NoTouchpad }

public static class Readiness
{
    public static ReadinessState For(bool hasTouchpad, bool windowsSwipesOn) =>
        !hasTouchpad ? ReadinessState.NoTouchpad
        : windowsSwipesOn ? ReadinessState.WindowsSwipesOn
        : ReadinessState.Ready;
}
