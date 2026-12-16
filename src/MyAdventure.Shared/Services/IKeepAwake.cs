namespace MyAdventure.Shared.Services;

public interface IKeepAwake
{
    void SetActive(bool active);
}

public sealed class NoKeepAwake : IKeepAwake
{
    public void SetActive(bool active)
    {
    }
}
