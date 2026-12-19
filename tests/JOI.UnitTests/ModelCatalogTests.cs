using JOI.AI;
using JOI.TestKit;

namespace JOI.UnitTests;

public sealed class ModelCatalogTests
{
    [Test]
    public void Parses_nvidia_models_response()
    {
        var json = """
        {"object":"list","data":[
          {"id":"meta/llama-3.1-70b-instruct","object":"model"},
          {"id":"mistralai/mixtral-8x22b-instruct-v0.1","object":"model"}
        ]}
        """;
        var ids = ModelCatalog.ParseModelIds(json);
        Assert.Equal(2, ids.Count);
        Assert.True(ids.Contains("meta/llama-3.1-70b-instruct"));
    }

    [Test]
    public void Tolerates_malformed_response()
    {
        Assert.Equal(0, ModelCatalog.ParseModelIds("").Count);
        Assert.Equal(0, ModelCatalog.ParseModelIds("   ").Count);
        // Non-JSON fallback accepts one candidate per line (slash or space = id shape),
        // so HTML garbage may yield a bogus line — callers validate with IsValidModelId.
        Assert.True(ModelCatalog.ParseModelIds("<html>oops</html>").Count <= 1, "bounded fallback");
        Assert.Equal(1, ModelCatalog.ParseModelIds("meta/llama-3.1-70b-instruct").Count);
    }

    [Test]
    public void Suggested_models_are_valid_ids()
    {
        Assert.True(ModelCatalog.IsValidModelId("meta/llama-3.1-70b-instruct"));
        Assert.True(ModelCatalog.IsValidModelId("mistralai/mistral-large-2-instruct"));
        Assert.False(ModelCatalog.IsValidModelId(""));
        Assert.False(ModelCatalog.IsValidModelId(null));
        Assert.False(ModelCatalog.IsValidModelId("bad\nid"));
        Assert.False(ModelCatalog.IsValidModelId("bad\"id"));
    }
}
