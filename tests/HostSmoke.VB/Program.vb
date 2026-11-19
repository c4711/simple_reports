' T-HOST-01, reduced for the phase 0b spike (implementation plan S2):
' an x86 VB.NET 4.8 app loads the facade, reads SQL Server Express through ReportConnection
' and renders PDF, using WithDatabase, SetParameter(index), RecordSelection, ReplaceTable and RowCount.
'
' Usage: HostSmoke.VB.exe <repository root> <output folder>
' Server: SR_TEST_SQLSERVER (default .\SQLEXPRESS), Windows authentication.
' Exit codes: 0 passed, 1 failed, 2 SQL Server not reachable (skipped).
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports SimpleReports
Imports SimpleReports.Data.SqlServer
Imports SimpleReports.Diagnostics

Module Program
    Private Const Database As String = "SimpleReportsHostSmoke"
    Private _failures As Integer
    Private _server As String = ".\SQLEXPRESS"

    Function Main(args As String()) As Integer
        If args.Length <> 2 Then
            Console.Error.WriteLine("Usage: HostSmoke.VB.exe <repository root> <output folder>")
            Return 1
        End If
        Dim root = args(0)
        Dim outDir = args(1)
        Directory.CreateDirectory(outDir)

        Dim configured = Environment.GetEnvironmentVariable("SR_TEST_SQLSERVER")
        If Not String.IsNullOrEmpty(configured) Then _server = configured

        Check(Not Environment.Is64BitProcess, "runs as a 32-bit process")

        Dim master = ConnectionString("master")
        Try
            Using c As New SqlConnection(master)
                c.Open()
            End Using
        Catch ex As SqlException
            Console.WriteLine("SKIP: SQL Server not reachable at " & _server & " (test plan 11.1): " & ex.Message)
            Return 2
        End Try

        CreateDatabase(master, Path.Combine(root, "tests", "sql", "spike.sql"))
        Try
            Run(Path.Combine(root, "samples", "spike", "orders.report.xml"), outDir)
        Catch ex As Exception
            Console.WriteLine("  FAIL unexpected " & ex.ToString())
            _failures += 1
        Finally
            Execute(master, "ALTER DATABASE [" & Database & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & Database & "];")
        End Try

        Console.WriteLine(If(_failures = 0, "HostSmoke: PASSED", "HostSmoke: FAILED (" & _failures & ")"))
        Return If(_failures = 0, 0, 1)
    End Function

    Private Sub Run(reportPath As String, outDir As String)
        ' One connection for the application; the database comes from the host's configuration (H3).
        Dim connection = ReportConnection.SqlServer(_server, "master").WithDatabase(Database)
        Dim engine As New ReportEngine(connection)

        Dim report = engine.Load(reportPath)
        report.Culture = CultureInfo.GetCultureInfo("de-DE")
        report.Now = New DateTime(2026, 11, 19, 10, 30, 0)

        ' H5: parameters by position. The report's own selection is {ord.Amount} >= {?MinAmount}.
        report.SetParameter(0, 250D)
        Check(report.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 250"), "RowCount with the report's selection")

        ' H4: a runtime selection formula in Crystal syntax replaces the report's own.
        report.RecordSelection = "{ord.Amount} >= {?MinAmount} and {cust.Country} = 'DE' and {ord.Status} <> 'open'"
        Dim expected = Scalar("SELECT COUNT(*) FROM orders o JOIN customers c ON c.CustomerNo = o.CustomerNo " &
                              "WHERE o.Amount >= 250 AND c.Country = N'DE' AND o.Status <> N'open'")
        Check(expected > 0 AndAlso report.RowCount = expected, "RowCount with a runtime selection (" & expected & " rows)")

        Dim pdf = Path.Combine(outDir, "hostsmoke.pdf")
        report.RenderPdf(pdf)
        CheckPdf(pdf)
        File.WriteAllText(Path.Combine(outDir, "hostsmoke.pagemodel.json"), report.DumpLayout(), New UTF8Encoding(False))

        ' H6: the same report on another table.
        report.ReplaceTable("orders", "orders_archive")
        report.RecordSelection = ""
        Check(report.RowCount = Scalar("SELECT COUNT(*) FROM orders_archive"), "RowCount after ReplaceTable without selection")
        Dim archivePdf = Path.Combine(outDir, "hostsmoke_archive.pdf")
        report.RenderPdf(archivePdf)
        CheckPdf(archivePdf)

        ' AD21: warnings (e.g. font substitution) are visible to the host.
        For Each d In report.Diagnostics
            Console.WriteLine("       diagnostic: " & d.ToString())
        Next

        ' Q28: report errors raise one ReportException with diagnostics.
        report.RecordSelection = "{ord.Amout} > 1"
        Try
            Dim n = report.RowCount
            Check(False, "an unknown field raises ReportException")
        Catch ex As ReportException
            Check(ex.Diagnostics(0).Code = "SR1101", "an unknown field gives SR1101: " & ex.Diagnostics(0).Message)
        End Try
    End Sub

    Private Sub CheckPdf(path As String)
        Dim bytes = File.ReadAllBytes(path)
        Check(bytes.Length > 1000 AndAlso Encoding.ASCII.GetString(bytes, 0, 5) = "%PDF-",
              "PDF written: " & IO.Path.GetFileName(path) & " (" & bytes.Length & " bytes)")
    End Sub

    Private Function ConnectionString(databaseName As String) As String
        Dim b As New SqlConnectionStringBuilder With {
            .DataSource = _server, .InitialCatalog = databaseName, .IntegratedSecurity = True, .ConnectTimeout = 5}
        Return b.ConnectionString
    End Function

    Private Function Scalar(sql As String) As Integer
        Using c As New SqlConnection(ConnectionString(Database))
            c.Open()
            Using cmd As New SqlCommand(sql, c)
                Return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture)
            End Using
        End Using
    End Function

    Private Sub CreateDatabase(masterConnection As String, scriptPath As String)
        Execute(masterConnection,
                "IF DB_ID('" & Database & "') IS NOT NULL BEGIN ALTER DATABASE [" & Database & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & Database & "]; END; " &
                "CREATE DATABASE [" & Database & "] COLLATE Latin1_General_CI_AS;")
        Dim batch As New StringBuilder()
        For Each line In File.ReadAllLines(scriptPath)
            If line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase) Then
                Execute(ConnectionString(Database), batch.ToString())
                batch.Clear()
            Else
                batch.AppendLine(line)
            End If
        Next
        If batch.ToString().Trim().Length > 0 Then Execute(ConnectionString(Database), batch.ToString())
    End Sub

    Private Sub Execute(connectionString As String, sql As String)
        Using c As New SqlConnection(connectionString)
            c.Open()
            Using cmd As New SqlCommand(sql, c)
                cmd.ExecuteNonQuery()
            End Using
        End Using
    End Sub

    Private Sub Check(condition As Boolean, what As String)
        If condition Then
            Console.WriteLine("  ok   " & what)
        Else
            Console.WriteLine("  FAIL " & what)
            _failures += 1
        End If
    End Sub
End Module
