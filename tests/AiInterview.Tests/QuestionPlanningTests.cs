using System.Text;
using System.Text.Json;
using AiInterview.Application.DTOs;
using AiInterview.Application.Services;
using AiInterview.Domain.Entities;
using Xunit;

namespace AiInterview.Tests;

public class QuestionPlanningTests
{
    [Fact]
    public void QaPlanCoversTenDistinctRoleRelevantTargetsAndSurvivesRetry()
    {
        var session = new InterviewSession { Id=Guid.Parse("8a103e34-8437-40e2-bad9-ae11fc4e8cf2"), Position=new Position{Name="QA/Tester"}, Kind=InterviewKind.Technical };
        var targets=Enumerable.Range(0,10).Select(n=>QuestionPlanning.Next(session,n)).ToArray();
        Assert.Equal(10,targets.Select(x=>x.Topic).Distinct().Count());
        Assert.Contains(targets,x=>x.Topic.Contains("boundary value"));
        Assert.Contains(targets,x=>x.Topic.Contains("regression"));
        Assert.Contains(targets,x=>x.Topic.Contains("REST API testing"));
        Assert.DoesNotContain(targets,x=>x.Topic.Contains("object-oriented"));
        Assert.Equal(targets[3],QuestionPlanning.Next(session,3));
    }
    [Fact]
    public void NewSessionsVaryTopicOrderWithoutLosingCoverage()
    {
        var orders=Enumerable.Range(0,12).Select(_=>new InterviewSession{Id=Guid.NewGuid(),Position=new Position{Name="QA/Tester"}})
            .Select(s=>string.Join('|',Enumerable.Range(0,5).Select(n=>QuestionPlanning.Next(s,n).Topic))).ToArray();
        Assert.True(orders.Distinct().Count()>1);
    }
    [Fact]
    public void DuplicateCheckIgnoresAccentCaseAndFormattingButAllowsDistinctQuestions()
    {
        string[] history=["Bạn kiểm tra API đăng nhập như thế nào khi mật khẩu không chính xác?"];
        Assert.True(QuestionPlanning.IsNearDuplicate("BAN KIEM TRA API DANG NHAP NHU THE NAO KHI MAT KHAU KHONG CHINH XAC!",history));
        Assert.True(QuestionPlanning.IsNearDuplicate("Bạn kiểm tra API đăng nhập như thế nào khi mật khẩu không chính xác? Hãy giải thích.",history));
        Assert.False(QuestionPlanning.IsNearDuplicate("Bạn phân biệt mức độ nghiêm trọng và độ ưu tiên của một lỗi như thế nào?",history));
    }
    [Fact]
    public void QuestionSchemaLeavesServerOwnedFlagsUnconstrained()
    {
        var root=JsonSerializer.SerializeToElement(AiPrompts.QuestionSchema(false));
        var fields=root.GetProperty("properties");
        Assert.False(fields.GetProperty("finished").TryGetProperty("enum",out _));
        Assert.False(fields.GetProperty("followUp").TryGetProperty("enum",out _));
        Assert.False(fields.GetProperty("isCoding").TryGetProperty("enum",out _));
        Assert.Equal("",fields.GetProperty("codeLanguage").GetProperty("enum")[0].GetString());
        Assert.False(fields.TryGetProperty("cvKeyword",out _));
        var cv=JsonSerializer.SerializeToElement(AiPrompts.QuestionSchema(false,true));
        Assert.Equal("string",cv.GetProperty("properties").GetProperty("cvKeyword").GetProperty("type").GetString());
        var required=cv.GetProperty("required").EnumerateArray().Select(x=>x.GetString()).ToArray();
        Assert.Contains("cvKeyword",required);
        Assert.Equal(required.Length,required.Distinct().Count());
    }

    private static readonly CvAnalysis Cv=new(){Summary="s",Projects=["Built InterviewLab with ASP.NET Core","Shop cart in React"],Experience=["Intern at Contoso testing APIs"],Skills=["SQL","C#","Docker"]};

    [Fact]
    public void CvItemsAskProjectsAndExperienceBeforeSkillsInAStableOrderPerSession()
    {
        var id=Guid.Parse("0f1f3c55-2a43-4b6c-9a51-0d2c8e0d8b11");
        var items=QuestionPlanning.CvItems(id,Cv);
        Assert.Equal(6,items.Length);
        Assert.Equal(Cv.Projects.Concat(Cv.Experience).Order(),items.Take(3).Order());
        Assert.Equal(Cv.Skills.Order(),items.Skip(3).Order());
        Assert.Equal(items,QuestionPlanning.CvItems(id,Cv));
        Assert.True(Enumerable.Range(0,10).Select(_=>string.Join('|',QuestionPlanning.CvItems(Guid.NewGuid(),Cv))).Distinct().Count()>=2);
        Assert.Empty(QuestionPlanning.CvItems(id,null));
        Assert.Empty(QuestionPlanning.CvItems(id,new CvAnalysis{Skills=[" ",""],Projects=[],Experience=[]}));
        var asked=new List<string?>();
        for(var i=0;i<5;i++){asked.Add(QuestionPlanning.NextCvItem(items,asked));if(i==0)asked.Add(null);}
        Assert.Equal(items.Take(5),asked.OfType<string>());
    }

    [Fact]
    public void CvItemsRotateWhenTheSessionHasMoreQuestionsThanItemsAndSurviveReanalysis()
    {
        string[] two=["Project A","SQL"];
        var asked=new List<string?>();
        for(var i=0;i<5;i++)asked.Add(QuestionPlanning.NextCvItem(two,asked));
        Assert.Equal(new[]{"Project A","SQL","Project A","SQL","Project A"},asked);
        Assert.Equal("New service",QuestionPlanning.NextCvItem(["Project A","New service","SQL"],["Project A","SQL"]));
        Assert.Null(QuestionPlanning.NextCvItem([],["Project A"]));
    }

    [Fact]
    public void LongCvItemsAreClippedToTheStoredLengthBeforeTheKeywordCheck()
    {
        var item=new string('a',980)+" Kubernetes "+new string('b',500)+" Terraform";
        var stored=Assert.Single(QuestionPlanning.CvItems(Guid.NewGuid(),new CvAnalysis{Projects=[item]}));
        Assert.Equal(QuestionPlanning.CvEvidenceLength,stored.Length);
        Assert.True(QuestionPlanning.CvKeywordFits("Kubernetes",stored,"How did you run Kubernetes?",null));
        Assert.False(QuestionPlanning.CvKeywordFits("Terraform",stored,"How did you use Terraform?",null));
        var emoji=new string('x',QuestionPlanning.CvEvidenceLength-1)+char.ConvertFromUtf32(0x1F600)+"tail";
        var cut=Assert.Single(QuestionPlanning.CvItems(Guid.NewGuid(),new CvAnalysis{Skills=[emoji]}));
        Assert.Equal(QuestionPlanning.CvEvidenceLength-1,cut.Length);
        Assert.False(char.IsHighSurrogate(cut[^1]));
    }

    [Theory]
    [InlineData("InterviewLab","Built InterviewLab with ASP.NET Core","Tell me how you designed InterviewLab.",true)]
    [InlineData("asp.net  CORE","Built InterviewLab with ASP.NET Core","Why did you choose ASP.NET Core here?",true)]
    [InlineData("","Built InterviewLab with ASP.NET Core","Tell me about InterviewLab.",false)]
    [InlineData("Django","Built InterviewLab with ASP.NET Core","Tell me about Django.",false)]
    [InlineData("InterviewLab","Built InterviewLab with ASP.NET Core","Tell me about your project.",false)]
    [InlineData("Java","Wrote Java services","Explain your JavaScript bundling.",false)]
    [InlineData("Interview","Built InterviewLab with ASP.NET Core","Tell me about Interview tooling.",false)]
    [InlineData("C","C","How do you manage memory in C?",true)]
    [InlineData("Go","Go, SQL","Why Go?",false)]
    public void CvKeywordMustBeAWholeWordOfTheItemRepeatedInTheQuestion(string keyword,string item,string question,bool expected) =>
        Assert.Equal(expected,QuestionPlanning.CvKeywordFits(keyword,item,question,null));

    [Theory]
    [InlineData("InterviewLab","Built InterviewLab with ASP.NET Core","Tell me about InterviewLab.","Projects: InterviewLab, an ASP.NET Core app",true)]
    [InlineData("Built","Built InterviewLab with ASP.NET Core","What was built in Built InterviewLab?","Projects: InterviewLab, an ASP.NET Core app",false)]
    [InlineData("Contoso","Thực tập tại Contoso kiểm thử API","Bạn làm gì ở Contoso?","Intern at Contoso, tested REST API",true)]
    [InlineData("kiểm thử","Thực tập tại Contoso kiểm thử API","Bạn kiểm thử gì?","Intern at Contoso, tested REST API",false)]
    [InlineData("Giao tiếp","Giao tiếp","Giao tiếp giúp gì cho dự án của bạn?","Skills: communication",true)]
    [InlineData("InterviewLab","Built InterviewLab with ASP.NET Core","Tell me about InterviewLab.","",true)]
    public void CvKeywordMustAlsoBeInTheCvTextWhenTheItemSharesAWordWithIt(string keyword,string item,string question,string cv,bool expected) =>
        Assert.Equal(expected,QuestionPlanning.CvKeywordFits(keyword,item,question,cv));

    [Fact]
    public void CvKeywordComparesWhitespaceRunsAsOneSpace() =>
        Assert.True(QuestionPlanning.CvKeywordFits("ASP.NET Core","Built with ASP.NET"+(char)9+"Core","Why ASP.NET"+(char)10+" Core?",null));

    [Fact]
    public void VietnameseKeywordsMatchAcrossUnicodeFormsInAnEnglishQuestion()
    {
        var item="Quản lý thư viện bằng C#".Normalize(NormalizationForm.FormD);
        var keyword="Quản lý thư viện".Normalize(NormalizationForm.FormC);
        Assert.True(QuestionPlanning.CvKeywordFits(keyword,item,"Walk me through the data model of Quản lý thư viện.","Dự án: QUẢN LÝ THƯ VIỆN"));
        Assert.True(QuestionPlanning.CvKeywordFits(keyword.Normalize(NormalizationForm.FormD),item,"How did you test Quản lý thư viện?",null));
        Assert.False(QuestionPlanning.CvKeywordFits("Quan ly thu vien",item,"Walk me through Quan ly thu vien.",null));
        Assert.Equal(item,Assert.Single(QuestionPlanning.CvItems(Guid.NewGuid(),new CvAnalysis{Projects=[item]})));
    }
}
