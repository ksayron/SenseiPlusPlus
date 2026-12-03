using Sensei.Mobile.Core.Contracts;
namespace Sensei.Mobile.Core;

public static class LearningPresentation
{
    public static string ResultLabel(Feedback feedback) => feedback.SelfReview is not null
        ? "Self review · " + feedback.SelfReview
        : feedback.Score switch { 1 => "Objective check · Correct", 0 => "Objective check · Not correct yet", _ => "Objective feedback" };
}
