package forge.game.card;

/** Package access to Forge's computed view, including granted abilities and copies. */
public final class BlockCapacity {
    private BlockCapacity() {}
    public static int of(CardView view) {
        return view.getCanBlockAny() ? Integer.MAX_VALUE : 1 + view.getBlockAdditional();
    }
}
