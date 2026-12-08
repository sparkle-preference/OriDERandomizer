public class RandomizerHoruResetCondition : Condition {
    public override bool Validate(IContext context) {
        return RandomizerHoruResetAction.Wanted;
    }
}
