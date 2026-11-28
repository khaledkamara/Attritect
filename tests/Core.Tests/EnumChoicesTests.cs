using System.ComponentModel.DataAnnotations;
using Attritect.Abstractions;
using Attritect.Core.Localization;
using Attritect.Core.Metadata;
using Attritect.Core.Schema;

namespace Attritect.Core.Tests;

public class EnumChoicesTests
{
    public enum Level
    {
        Low = 1,
        [Display(Name = "Middle level")] Mid = 5,
        High = 9,
    }

    private sealed class Task1
    {
        public int Id { get; set; }
        public Level Level { get; set; }
        public Level? Optional { get; set; }
        public int Count { get; set; }
        public Level Starting { get; set; }
        public bool Active { get; set; }
    }

    [CrudPage("tasks", Entity = typeof(Task1))]
    private sealed class TaskModel
    {
        public int Id { get; set; }
        [Grid, Search(Op.Eq), Field] public Level Level { get; set; }
        [Field] public Level? Optional { get; set; }
        [Field] public int Count { get; set; }
        [Field] public Level Starting { get; set; } = Level.Mid;     // an initial value: forms prefill it
        [Field] public bool Active { get; set; }
    }

    [Fact]
    public void Enum_properties_list_their_choices_in_grid_search_and_form()
    {
        var options = new CrudEngineOptions();
        var page = new PageMetadataProvider().Build(typeof(TaskModel), options);
        var schema = new PageSchemaBuilder(new PageRegistry([page]), new CrudText(options))
            .Build(page, new PermissionsSchema(true, true, true, true));

        var field = schema.Fields.Single(f => f.Name == "level");
        Assert.Equal("select", field.Input);
        Assert.Equal([(1, "Low"), (5, "Middle level"), (9, "High")], field.Choices!.Select(c => ((int)c.Value, c.Text)));
        Assert.Equal(3, schema.Columns.Single(c => c.Name == "level").Choices!.Count);
        Assert.Equal(3, schema.Search.Single(s => s.Name == "level").Choices!.Count);
        Assert.Equal(3, schema.Fields.Single(f => f.Name == "optional").Choices!.Count);
        Assert.Null(schema.Fields.Single(f => f.Name == "count").Choices);
    }

    [Fact]
    public void Value_types_are_required_and_initial_values_become_defaults()
    {
        var options = new CrudEngineOptions();
        var page = new PageMetadataProvider().Build(typeof(TaskModel), options);
        var fields = new PageSchemaBuilder(new PageRegistry([page]), new CrudText(options))
            .Build(page, new PermissionsSchema(true, true, true, true)).Fields.ToDictionary(f => f.Name);

        Assert.True(fields["level"].Required);       // non-nullable enum: never empty
        Assert.True(fields["count"].Required);       // non-nullable number
        Assert.False(fields["optional"].Required);   // Level?
        Assert.False(fields["active"].Required);     // a checkbox: unticked is a value

        Assert.Equal(Level.Mid, fields["starting"].Default);
        Assert.Null(fields["count"].Default);        // 0 is "no initial value"
        Assert.Null(fields["level"].Default);
    }
}
