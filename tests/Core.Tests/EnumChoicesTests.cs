using System.ComponentModel.DataAnnotations;
using ArchitectureEngine.Abstractions;
using ArchitectureEngine.Core.Localization;
using ArchitectureEngine.Core.Metadata;
using ArchitectureEngine.Core.Schema;

namespace ArchitectureEngine.Core.Tests;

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
    }

    [CrudPage("tasks", Entity = typeof(Task1))]
    private sealed class TaskModel
    {
        public int Id { get; set; }
        [Grid, Search(Op.Eq), Field] public Level Level { get; set; }
        [Field] public Level? Optional { get; set; }
        [Field] public int Count { get; set; }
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
}
