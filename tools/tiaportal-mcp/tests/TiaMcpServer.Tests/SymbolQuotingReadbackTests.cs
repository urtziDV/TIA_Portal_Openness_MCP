using System;
using TiaMcpServer.ModelContextProtocol;

// -----------------------------------------------------------------------------
//  Quotes in readback wrap individual components only, never the entire path
//  (issue #42).
//
//  Defect: global variables read back as "HMI.Layer_Distance" (in SCL that is
//  a completely different global symbol named HMI.Layer_Distance), and members
//  with special characters read back as "HMI.M/A" / #my var (M/A parsed as
//  division, my var parsed as two tokens).
//
//  The StructuredText below is a real TIA V21 export (2026-09-17, compiled with
//  0 errors / 0 warnings, exported via ExportBlock), with only UIds and
//  namespaces stripped. Key fact: V21 only sets HasQuotes=true on the global
//  root component; M/A and my var do NOT carry HasQuotes, so quoting cannot
//  rely on that attribute alone.
//  Every assertion line matches the original SCL source fed to TIA.
// -----------------------------------------------------------------------------
internal static class SymbolQuotingReadbackTests
{
    private static string Block(string units) =>
        "<Document><SW.Blocks.FB ID=\"0\"><AttributeList><Name>Probe42</Name></AttributeList>"
      + "<ObjectList>" + units + "</ObjectList></SW.Blocks.FB></Document>";

    private static string SclUnit(string structuredText) =>
        "<SW.Blocks.CompileUnit ID=\"1\"><AttributeList><NetworkSource>" + structuredText
      + "</NetworkSource><ProgrammingLanguage>SCL</ProgrammingLanguage></AttributeList></SW.Blocks.CompileUnit>";

    private const string RealV21Export = """
<StructuredText><NewLine />
<Blank /><Access Scope="LocalVariable"><Symbol><Component Name="Postion"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="LiteralConstant"><Constant><ConstantValue>0</ConstantValue></Constant></Access><Blank /><Token Text="+" /><Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="Layer_Distance" /></Symbol></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="Postion"><Token Text="[" /><Access Scope="LocalVariable"><Symbol><Component Name="i" /></Symbol></Access><Token Text="]" /></Component></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="LocalVariable"><Symbol><Component Name="Postion"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="M/A" /></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="LiteralConstant"><Constant><ConstantValue>TRUE</ConstantValue></Constant></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="Axis" /><Token Text="." /><Component Name="Ctrl" /><Token Text="." /><Component Name="A_Speed_Set" /></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="LiteralConstant"><Constant><ConstantValue>30</ConstantValue></Constant></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="Grid"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="," /><Blank /><Access Scope="LocalVariable"><Symbol><Component Name="i" /></Symbol></Access><Token Text="]" /></Component></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="LiteralConstant"><Constant><ConstantValue>2</ConstantValue></Constant></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="Call"><CallInfo BlockType="FC"><Instance Scope="GlobalVariable"><Component Name="DeviceStatus" /></Instance><Token Text="(" /><Parameter Name="DeviceStatus"><Blank /><Token Text="=&gt;" /><Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="DeviceStatus" /></Symbol></Access></Parameter><Token Text=")" /></CallInfo></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="LocalVariable"><Symbol><Component Name="Delay_Time"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access><Access Scope="Call"><Instruction><Token Text="(" /><Parameter Name="IN"><Blank /><Token Text=":=" /><Blank /><Access Scope="LocalVariable"><Symbol><Component Name="TakeTemp" /></Symbol></Access></Parameter><Token Text="," /><Blank /><Parameter Name="PT"><Blank /><Token Text=":=" /><Blank /><Access Scope="LocalConstant"><Constant Name="DelayTime" /></Access></Parameter><Token Text="," /><Blank /><Parameter Name="Q"><Blank /><Token Text="=&gt;" /><Blank /><Access Scope="LocalVariable"><Symbol><Component Name="Dealy_Q"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access></Parameter><Token Text=")" /></Instruction></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="LocalVariable"><Symbol><Component Name="my var" /></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="M/A" /></Symbol></Access><Blank /><Token Text="AND" /><Blank /><Access Scope="LocalVariable"><Symbol><Component Name="Dealy_Q"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access><Token Text=";" /><NewLine />
<Blank /><Access Scope="LocalVariable"><Symbol><Component Name="Postion"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>2</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access><Blank /><Token Text=":=" /><Blank /><Access Scope="Call"><Instruction Name="ABS"><Token Text="(" /><NamelessParameter><Access Scope="LocalVariable"><Symbol><Component Name="Postion"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>1</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access><Blank /><Token Text="-" /><Blank /><Access Scope="GlobalVariable"><Symbol><Component Name="HMI"><BooleanAttribute Name="HasQuotes">true</BooleanAttribute></Component><Token Text="." /><Component Name="Postion"><Token Text="[" /><Access Scope="LiteralConstant"><Constant><ConstantValue>2</ConstantValue></Constant></Access><Token Text="]" /></Component></Symbol></Access></NamelessParameter><Token Text=")" /></Instruction></Access><Token Text=";" /><NewLine />
</StructuredText>
""";

    // Original SCL lines fed to TIA (0 errors / 0 warnings); readback must match line-by-line.
    private static readonly string[] SourceLines =
    {
        "#Postion[1] := 0 + \"HMI\".Layer_Distance;",
        "\"HMI\".Postion[#i] := #Postion[1];",
        "\"HMI\".\"M/A\" := TRUE;",
        "\"HMI\".Axis.Ctrl.A_Speed_Set := 30;",
        "\"HMI\".Grid[1, #i] := 2;",
        "\"DeviceStatus\"(DeviceStatus => \"HMI\".DeviceStatus);",
        "#Delay_Time[1](IN := #TakeTemp, PT := #DelayTime, Q => #Dealy_Q[1]);",
        "#\"my var\" := \"HMI\".\"M/A\" AND #Dealy_Q[1];",
        "#Postion[2] := ABS(#Postion[1] - \"HMI\".Postion[2]);",
    };

    public static void Run(Action<bool, string> check)
    {
        string real = LadTextRenderer.Render(Block(SclUnit(RealV21Export)));
        foreach (var line in SourceLines)
            check(real.Contains(line), "real V21 export line-by-line readback: " + line);
        check(!real.Contains("\"HMI.Layer_Distance\""), "[sentinel] quotes must not wrap entire path \"HMI.Layer_Distance\"");
        check(!real.Contains("\"HMI.M/A\""), "[sentinel] member containing '/' must not be merged into root quotes");
        check(!real.Contains("#my var"), "[sentinel] local name containing space must not appear unquoted as #my var");

        // LAD operands go through the same ReadAccess: global paths quote only root and special members.
        string lad = LadTextRenderer.Render(Block(
            "<SW.Blocks.CompileUnit ID=\"2\"><AttributeList><NetworkSource><FlgNet><Parts>"
          + "<Access Scope=\"GlobalVariable\" UId=\"21\"><Symbol><Component Name=\"ModbusTCP_DB\" /><Component Name=\"ModbusTcpConfig\" /><Component Name=\"M/A\" /></Symbol></Access>"
          + "<Access Scope=\"GlobalVariable\" UId=\"24\"><Symbol><Component Name=\"Run\" /></Symbol></Access>"
          + "<Part Name=\"Contact\" UId=\"30\" /><Part Name=\"Coil\" UId=\"31\" />"
          + "</Parts><Wires>"
          + "<Wire><Powerrail /><NameCon UId=\"30\" Name=\"in\" /></Wire>"
          + "<Wire><IdentCon UId=\"21\" /><NameCon UId=\"30\" Name=\"operand\" /></Wire>"
          + "<Wire><NameCon UId=\"30\" Name=\"out\" /><NameCon UId=\"31\" Name=\"in\" /></Wire>"
          + "<Wire><IdentCon UId=\"24\" /><NameCon UId=\"31\" Name=\"operand\" /></Wire>"
          + "</Wires></FlgNet></NetworkSource><ProgrammingLanguage>LAD</ProgrammingLanguage></AttributeList>"
          + "</SW.Blocks.CompileUnit>"));
        check(lad.Contains("\"ModbusTCP_DB\".ModbusTcpConfig.\"M/A\""), "LAD global operand quotes only root component and special member");
        check(lad.Contains("\"Run\" ( )"), "[reverse sentinel] LAD single-component global coil remains \"Run\"");

        // Call instance and named constants follow the same rule: local name needing quotes becomes #"name".
        string inst = LadTextRenderer.Render(Block(SclUnit(
            "<StructuredText><Access Scope=\"Call\"><CallInfo BlockType=\"FB\" Name=\"MotorFb\">"
          + "<Instance Scope=\"LocalVariable\"><Component Name=\"motor 1\" /></Instance>"
          + "<Token Text=\"(\" /><Token Text=\")\" /></CallInfo></Access><Token Text=\";\" /></StructuredText>")));
        check(inst.Contains("#\"motor 1\"();"), "multi-instance name with space reads back as #\"motor 1\"()");

        // Reverse sentinel: plain Unicode identifiers must not get unnecessary quotes.
        string plain = LadTextRenderer.Render(Block(SclUnit(
            "<StructuredText><Access Scope=\"LocalVariable\"><Symbol><Component Name=\"Motor\" /><Token Text=\".\" /><Component Name=\"Speed\" /></Symbol></Access>"
          + "<Blank /><Token Text=\":=\" /><Blank />"
          + "<Access Scope=\"LocalVariable\"><Symbol><Component Name=\"Velocidad_Válvula\" /></Symbol></Access><Token Text=\";\" /></StructuredText>")));
        check(plain.Contains("#Motor.Speed := #Velocidad_Válvula;"), "[reverse sentinel] plain identifier (with non-ASCII UTF-8 letters) stays unquoted");
    }
}
