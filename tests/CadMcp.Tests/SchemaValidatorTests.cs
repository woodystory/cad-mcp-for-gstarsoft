using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>T4 schema 样例回归——每命令合法/非法样例各一（SDP §7.3.1 契约⑥验收·M1.1-5）</summary>
public class SchemaValidatorTests
{
    [Fact]
    public void All_Commands_Have_Schema_Registered()
    {
        // 方法表 42 条逐一注册（§7.3.0 登记表权威值）
        var expected = new[] {
            "health","get_doc_info","list_layers","list_blocks","list_layouts","list_text_styles",
            "erase_entity","create_layer","delete_layer","save_doc","saveas_doc","open_doc",
            "set_block_attr","modify_text","copy_entity","move_entity",
            "query_entities","get_entity","read_xdata","read_xrecord","search_text","extract_device_list",
            "read_dwg_offline","measure_distance","intersect_with","point_in_poly","highlight_entities",
            "zoom_extents","zoom_window","zoom_to_entity",
            "select_by_filter","create_line","create_circle","create_arc","create_polyline","create_spline",
            "create_ellipse","create_hatch","create_text","create_dimension","create_block","insert_block",
            "block_intersect","set_layer_props","modify_entity","write_xdata","add_group","delete_group",
            "create_dwg","create_dwg2","set_entity_visibility","resume_batch",
        };
        foreach (var cmd in expected)
            Assert.True(ParamSchemas.All.ContainsKey(cmd), $"缺 schema 注册：{cmd}");
        // 42 池 + batch_execute（M3.1 编排命令——薄桥校验用，非 LLM 工具池成员）
        // 53 池（43 + 批A/B 十条新命令——M5 #31/33）+ batch_execute 编排（M3.1——薄桥校验用）
        Assert.Equal(56, ParamSchemas.All.Count);
    }

    [Fact]
    public void CreateLine_Valid_Params_Pass()
    {
        var schema = ParamSchemas.All["create_line"];
        var payload = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"p1":{"x":0,"y":0},"p2":{"x":100,"y":50}}""");
        var result = SchemaValidator.Validate(payload, schema);
        Assert.True(result.IsValid);
    }

    [Fact]
    public void CreateLine_Missing_P2_Fails_With_Reason()
    {
        var schema = ParamSchemas.All["create_line"];
        var payload = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"p1":{"x":0,"y":0}}""");
        var result = SchemaValidator.Validate(payload, schema);
        Assert.False(result.IsValid);
        Assert.Contains(result.Reasons, r => r.Contains("p2"));
    }

    [Fact]
    public void CreateCircle_Wrong_Type_Fails()
    {
        var schema = ParamSchemas.All["create_circle"];
        var payload = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"center":{"x":0,"y":0},"radius":"abc"}""");
        var result = SchemaValidator.Validate(payload, schema);
        Assert.False(result.IsValid);
        Assert.Contains(result.Reasons, r => r.Contains("radius"));
    }

    [Fact]
    public void ResumeBatch_Decision_Required()
    {
        var schema = ParamSchemas.All["resume_batch"];
        var payload = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"batch_id":"b-1"}""");
        var result = SchemaValidator.Validate(payload, schema);
        Assert.False(result.IsValid);       // 缺 decision
    }

    [Fact]
    public void Null_Params_Fails_For_Required_Schema()
    {
        var schema = ParamSchemas.All["get_entity"];
        var result = SchemaValidator.Validate(null, schema);
        Assert.False(result.IsValid);
    }
}
