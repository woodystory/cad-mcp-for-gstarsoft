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
            "get_block_usage_stats","delete_block_definition",   // v1.1 Track1.2 增量
            "purge_drawing",                                     // v1.1 Track1.3 增量：白盒清理
        };
        foreach (var cmd in expected)
            Assert.True(ParamSchemas.All.ContainsKey(cmd), $"缺 schema 注册：{cmd}");
        // 42 池 + batch_execute（M3.1 编排命令——薄桥校验用，非 LLM 工具池成员）
        // 53 池（43 + 批A/B 十条新命令——M5 #31/33）+ batch_execute 编排（M3.1——薄桥校验用）
        // v1.1 Track1.2：58 池（+get_block_usage_stats +delete_block_definition）
        // v1.1 Track1.3：59 池（+purge_drawing）
        Assert.Equal(59, ParamSchemas.All.Count);
    }

    // ── U1（v1.1 Track1.2 L2 补测）：新命令 schema 定向断言——四闸闸4 漏配回归锁 ──
    [Fact]
    public void U1_New_Commands_Schema_Contract()
    {
        // delete_block_definition：block_name 必填——缺参必须校验不过（闸4 拦截）
        var schema = ParamSchemas.All["delete_block_definition"];
        Assert.True(schema.Required.ContainsKey("block_name"));
        // 空参数 → 短路"params 缺失"；有 params 缺字段 → 逐字段报 block_name（两条校验路径都锁）
        var empty = SchemaValidator.Validate(new Dictionary<string, object>(), schema);
        Assert.False(empty.IsValid);
        var missing = SchemaValidator.Validate(new Dictionary<string, object> { ["other"] = "x" }, schema);
        Assert.False(missing.IsValid);
        Assert.Contains(missing.Reasons, r => r.Contains("block_name"));
        // 合法参数过校验
        var valid = SchemaValidator.Validate(new Dictionary<string, object> { ["block_name"] = "test_block" }, schema);
        Assert.True(valid.IsValid);
        // get_block_usage_stats：无参 schema——空参数通过
        var statsSchema = ParamSchemas.All["get_block_usage_stats"];
        Assert.Empty(statsSchema.Required);
        Assert.True(SchemaValidator.Validate(new Dictionary<string, object>(), statsSchema).IsValid);
        // purge_drawing（v1.1 Track1.3）：无必填参——空参数通过（dry_run 默认 true 语义在壳侧）
        var purgeSchema = ParamSchemas.All["purge_drawing"];
        Assert.Empty(purgeSchema.Required);
        Assert.True(SchemaValidator.Validate(new Dictionary<string, object>(), purgeSchema).IsValid);
        Assert.True(SchemaValidator.Validate(new Dictionary<string, object> { ["dry_run"] = true }, purgeSchema).IsValid);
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

    // ==================== v1.0.1 候选（2026-12-08）：A/B 契约参数 schema ====================

    [Fact]
    public void QueryEntities_WithAttributes_Optional_Passes()
    {
        // A 项：with_attributes 为可选 boolean——不带必过，带也过
        var schema = ParamSchemas.All["query_entities"];
        var empty = SchemaValidator.Validate(new Dictionary<string, object>(), schema);
        Assert.True(empty.IsValid);
        var withAttr = SchemaValidator.Validate(
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"with_attributes":true,"layer":"E-TEST"}"""),
            schema);
        Assert.True(withAttr.IsValid, string.Join(";", withAttr.Reasons));
    }

    [Fact]
    public void ExtractDeviceList_FrameFilter_BlockName_Optional_Passes()
    {
        // B1/B2：block_name 与 frame_filter 均可选 string——语义契约在 schema 层固定（接线在壳侧实现）
        var schema = ParamSchemas.All["extract_device_list"];
        var withBoth = SchemaValidator.Validate(
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"block_name":"serjy","frame_filter":"0,0,100,100"}"""),
            schema);
        Assert.True(withBoth.IsValid, string.Join(";", withBoth.Reasons));
    }

    // ==================== v1.0.0b·#g18（2026-12-08）：highlight 可选参 ====================

    [Fact]
    public void ExtractDeviceList_Highlight_Optional_Passes()
    {
        // #g18：highlight 可选 boolean——不带必过（向后兼容），三参齐发也过
        var schema = ParamSchemas.All["extract_device_list"];
        var empty = SchemaValidator.Validate(new Dictionary<string, object>(), schema);
        Assert.True(empty.IsValid);
        var allThree = SchemaValidator.Validate(
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"block_name":"$Equip$00002649","frame_filter":"0,0,100,100","highlight":true}"""),
            schema);
        Assert.True(allThree.IsValid, string.Join(";", allThree.Reasons));
        var wrongType = SchemaValidator.Validate(
            System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>("""{"highlight":"yes"}"""),
            schema);
        Assert.False(wrongType.IsValid);   // 类型错误拒——boolean 契约
    }
}
