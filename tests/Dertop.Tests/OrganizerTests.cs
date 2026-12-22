using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Dertop.Core;
using Xunit;

public sealed class OrganizerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dertop-test-" + Guid.NewGuid().ToString("N"));
    private readonly string _desk, _shared, _journals;
    private readonly Organizer _app;

    public OrganizerTests()
    {
        Categories.Turkish = true;
        _desk = Path.Combine(_root, "Masaüstü");
        _shared = Path.Combine(_root, "Ortak");
        _journals = Path.Combine(_root, "journal");
        Directory.CreateDirectory(_desk);
        Directory.CreateDirectory(_shared);
        _app = new Organizer(_desk, _shared, _journals);
    }

    public void Dispose() => Directory.Delete(_root, true);

    private string Desk(params string[] parts) => Path.Combine(new[] { _desk }.Concat(parts).ToArray());

    private void Put(params string[] names)
    {
        foreach (var n in names) File.WriteAllText(Desk(n), "içerik:" + n);
    }

    private Dictionary<string, string> Snapshot() =>
        Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Where(f => !f.StartsWith(_journals)).ToDictionary(f => f, File.ReadAllText);

    [Fact]
    public void Sorts_by_kind_and_undo_restores_everything()
    {
        Directory.CreateDirectory(Desk("proje"));
        File.WriteAllText(Desk("proje", "a.pdf"), "iç");
        Put("ğüşıİ.jpg", "rapor.pdf", "not.txt", "film.mp4", "ses.mp3", "arşiv.rar", "oyun.lnk", "site.url", "kur.msi", "x.bilinmez", "uzantısız");
        File.WriteAllText(Path.Combine(_shared, "Brave.lnk"), "ortak");
        var before = Snapshot();

        var r = _app.Organize();

        Assert.Equal(12, r.Done.Count);
        Assert.True(File.Exists(Desk("Resimler", "ğüşıİ.jpg")));
        Assert.True(File.Exists(Desk("PDF", "rapor.pdf")));
        Assert.True(File.Exists(Desk("Kısayollar", "Brave.lnk")));
        Assert.True(File.Exists(Desk("Diğer", "uzantısız")));
        Assert.True(File.Exists(Desk("proje", "a.pdf")));
        Assert.Empty(Directory.GetFiles(_desk));

        Assert.True(_app.CanUndo);
        Assert.Equal(12, _app.Undo().Done.Count);
        Assert.Equal(before, Snapshot());
        Assert.Equal(new[] { Desk("proje") }, Directory.GetDirectories(_desk));
        Assert.False(_app.CanUndo);
    }

    [Fact]
    public void Programs_partials_and_hidden_files_stay()
    {
        Put("a.exe", "b.bat", "c.ps1", "d.crdownload", "desktop.ini", "gizli.pdf");
        File.SetAttributes(Desk("gizli.pdf"), FileAttributes.Hidden);
        File.SetAttributes(Desk("desktop.ini"), FileAttributes.Hidden | FileAttributes.System);
        var r = _app.Organize();
        Assert.Empty(r.Done);
        Assert.Equal(3, r.Stays.Count(s => s.Reason == StayReason.Program));
        Assert.Equal(1, r.Stays.Count(s => s.Reason == StayReason.Downloading));
        Assert.Equal(6, Directory.GetFiles(_desk).Length);
        Assert.False(_app.CanUndo);
    }

    [Fact]
    public void Same_name_never_overwrites()
    {
        Directory.CreateDirectory(Desk("PDF"));
        File.WriteAllText(Desk("PDF", "a.pdf"), "eski");
        Put("a.pdf");
        _app.Organize();
        Assert.Equal("eski", File.ReadAllText(Desk("PDF", "a.pdf")));
        Assert.Equal("içerik:a.pdf", File.ReadAllText(Desk("PDF", "a (2).pdf")));
        File.WriteAllText(Desk("a.pdf"), "yeni gelen");
        _app.Undo();
        Assert.Equal("yeni gelen", File.ReadAllText(Desk("a.pdf")));
        Assert.Equal("içerik:a.pdf", File.ReadAllText(Desk("a (2).pdf")));
        Assert.True(Directory.Exists(Desk("PDF"))); // was the user's folder
    }

    [Fact]
    public void A_file_named_like_a_category_does_not_block()
    {
        Put("PDF", "a.pdf");
        var before = Snapshot();
        Assert.Equal(2, _app.Organize().Done.Count);
        _app.Undo();
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Open_file_stays_and_is_reported()
    {
        Put("açık.docx", "b.pdf");
        using (new FileStream(Desk("açık.docx"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r = _app.Organize();
            Assert.Single(r.Done);
            Assert.Equal(StayReason.InUse, r.Stays.Single().Reason);
        }
        Assert.True(File.Exists(Desk("açık.docx")));
    }

    [Fact]
    public void Retry_belongs_to_the_same_run()
    {
        Put("açık.docx", "b.pdf");
        var before = Snapshot();
        using (new FileStream(Desk("açık.docx"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _app.Organize();
            Assert.Empty(_app.Organize(continueLast: true).Done);
            Assert.True(File.Exists(Desk("PDF", "b.pdf")));
        }
        Assert.Single(_app.Organize(continueLast: true).Done);
        Assert.Equal(2, _app.Undo().Done.Count);
        Assert.Equal(before, Snapshot());
        Assert.False(_app.CanUndo);
    }

    [Fact]
    public void Retry_after_nothing_moved_does_not_join_an_older_run()
    {
        Put("dün.pdf");
        _app.Organize();
        Put("bugün.docx");
        using (new FileStream(Desk("bugün.docx"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Empty(_app.Organize().Done);
        Assert.Single(_app.Organize(continueLast: true).Done);
        Assert.Single(_app.Undo().Done);
        Assert.True(File.Exists(Desk("bugün.docx")));
        Assert.True(File.Exists(Desk("PDF", "dün.pdf")));
    }

    [Fact]
    public void Undo_denied_by_Windows_does_not_block_older_runs()
    {
        Put("a.pdf");
        _app.Organize();
        File.WriteAllText(Path.Combine(_shared, "Ortak.lnk"), "x");
        _app.Organize();
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var acl = Directory.GetAccessControl(_shared);
        acl.AddAccessRule(rule);
        Directory.SetAccessControl(_shared, acl);
        try { Assert.Equal(StayReason.NoPermission, _app.Undo().Stays.Single().Reason); }
        finally
        {
            acl.RemoveAccessRule(rule);
            Directory.SetAccessControl(_shared, acl);
        }
        Assert.True(File.Exists(Desk("Kısayollar", "Ortak.lnk")));
        _app.Undo();
        Assert.True(File.Exists(Desk("a.pdf")));
    }

    [Fact]
    public void Undo_removes_read_only_folders_and_survives_one_it_cannot_remove()
    {
        Put("a.pdf", "b.jpg");
        _app.Organize();
        File.SetAttributes(Desk("Resimler"), FileAttributes.Directory | FileAttributes.ReadOnly);
        var here = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(Desk("PDF")); // keeps the folder in use
        try { Assert.Equal(2, _app.Undo().Done.Count); }
        finally { Directory.SetCurrentDirectory(here); }
        Assert.False(Directory.Exists(Desk("Resimler")));
        Assert.False(_app.CanUndo);
    }

    [Fact]
    public void Undo_can_be_retried_after_a_file_was_open()
    {
        Put("a.pdf", "b.pdf");
        var before = Snapshot();
        _app.Organize();
        using (new FileStream(Desk("PDF", "a.pdf"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(StayReason.InUse, _app.Undo().Stays.Single().Reason);
        Assert.True(_app.CanUndo);
        Assert.Empty(_app.Undo().Stays);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Undo_works_after_a_crash()
    {
        Put("a.pdf", "b.pdf", "c.pdf");
        var before = Snapshot();
        Assert.Throws<InvalidOperationException>(() =>
            _app.Organize((i, n, c) => { if (i == 2) throw new InvalidOperationException(); }));
        // The next step was announced (whole line) or cut off mid-line, but never happened.
        var log = Directory.GetFiles(_journals).Single();
        File.AppendAllText(log, "MOVE\t" + Desk("c.pdf") + "\t" + Desk("PDF", "c.pdf") + "\nMOVE\t" + Desk("yar"));
        Assert.Equal(2, _app.Undo().Done.Count);
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void Undo_reports_deleted_files_and_keeps_folders_with_new_files()
    {
        Put("a.pdf", "b.pdf");
        _app.Organize();
        File.Delete(Desk("PDF", "a.pdf"));
        File.WriteAllText(Desk("PDF", "sonradan.pdf"), "x");
        var r = _app.Undo();
        Assert.Equal(StayReason.Missing, r.Stays.Single().Reason);
        Assert.Single(r.Done);
        Assert.True(File.Exists(Desk("PDF", "sonradan.pdf")));
    }

    [Fact]
    public void Second_run_reuses_folders_and_each_run_can_be_undone()
    {
        Put("a.pdf");
        _app.Organize();
        Put("b.pdf");
        var r = _app.Organize();
        Assert.Single(r.Done);
        Assert.Empty(r.Stays);
        Assert.Equal(2, Directory.GetFiles(Desk("PDF")).Length);
        _app.Undo();
        Assert.True(File.Exists(Desk("b.pdf")));
        Assert.False(File.Exists(Desk("a.pdf")));
        _app.Undo();
        Assert.True(File.Exists(Desk("a.pdf")));
        Assert.False(Directory.Exists(Desk("PDF")));
    }

    [Fact]
    public void Downloads_sorts_setup_files_and_leaves_running_downloads()
    {
        var app = new Organizer(_desk, null, _journals, true);
        Put("kur.exe", "KUR2.EXE", "kur.msi", "betik.bat", "a.zip", "b.zip.part");
        File.WriteAllText(Desk("b.zip"), ""); // placeholder of the running download
        var before = Snapshot();
        var r = app.Organize();
        Assert.Equal(3, Directory.GetFiles(Desk("Kurulumlar")).Length);
        Assert.Equal(4, r.Done.Count);
        Assert.Equal(2, r.Stays.Count(s => s.Reason == StayReason.Downloading));
        Assert.True(File.Exists(Desk("b.zip")));
        Assert.True(File.Exists(Desk("betik.bat")));
        Assert.Equal(3, app.LastRun().Count(i => i.Category == "Kurulumlar"));
        app.Undo();
        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void This_app_stays_when_run_from_the_downloads_folder()
    {
        var self = typeof(Organizer).Assembly.Location;
        var scan = new Organizer(Path.GetDirectoryName(self), null, _journals, true).Scan();
        Assert.DoesNotContain(scan.Items, i => i.Path == self);
    }

    [Fact]
    public void Undo_puts_icons_back_where_they_were_before_the_first_try()
    {
        Put("sağ alt.pdf", "açık.docx");
        var reads = 0;
        List<IconSpot> restored = null;
        _app.ReadIcons = () => { reads++; return new List<IconSpot> { new IconSpot(Desk("sağ alt.pdf"), 1804, -932) }; };
        _app.RestoreIcons = icons => { Assert.True(File.Exists(Desk("sağ alt.pdf"))); restored = icons; };
        using (new FileStream(Desk("açık.docx"), FileMode.Open, FileAccess.Read, FileShare.None)) _app.Organize();
        _app.Organize(continueLast: true);
        Assert.Equal(1, reads);
        _app.Undo();
        var spot = Assert.Single(restored);
        Assert.Equal((Desk("sağ alt.pdf"), 1804, -932), (spot.Path, spot.X, spot.Y));
    }

    [Fact]
    public void Done_items_tell_their_folder()
    {
        Put("PDF", "a.pdf"); // the file "PDF" forces the folder name "PDF (2)"
        Assert.Contains(_app.Organize().Done, i => i.Category == "PDF" && i.Folder == Desk("PDF (2)"));
    }

    [Fact]
    public void System_program_and_project_folders_are_refused()
    {
        Assert.False(Organizer.HoldsProgram(_desk));
        Assert.False(Organizer.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)));
        Assert.True(Organizer.IsProtected(@"C:\Windows\System32"));
        Assert.True(Organizer.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\"));
        Assert.True(Organizer.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.True(Organizer.IsProtected(@"C:\"));
        Directory.CreateDirectory(Desk("depo", ".git"));
        Assert.True(Organizer.HoldsProgram(Desk("depo")));
        Put("oyun.dll");
        Assert.True(Organizer.HoldsProgram(_desk));
    }

    [Fact]
    public void Undo_records_of_a_folder_do_not_depend_on_how_its_path_is_written()
    {
        Assert.Equal(Organizer.Key(@"C:\Belgeler"), Organizer.Key(@"c:\belgeler\"));
        Assert.NotEqual(Organizer.Key(@"C:\Belgeler"), Organizer.Key(@"C:\Belgeler2"));
    }

    [Fact]
    public void English_names_and_folders_of_both_languages_are_known()
    {
        Put("a.jpg");
        _app.Organize();
        Categories.Turkish = false;
        Put("b.jpg", "c.lnk", "d.bilinmez");
        var r = _app.Organize();
        Assert.Empty(r.Stays);
        Assert.True(File.Exists(Desk("Resimler", "b.jpg"))); // no second folder for the same kind
        Assert.False(Directory.Exists(Desk("Pictures")));
        Assert.True(File.Exists(Desk("Shortcuts", "c.lnk")));
        Assert.True(File.Exists(Desk("Other", "d.bilinmez")));
    }

    [Fact]
    public void Turkish_culture_does_not_break_upper_case_extensions()
    {
        Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
        Assert.Equal("Resimler", Categories.Of("A.GIF"));
        Assert.Equal("Kurulumlar", Categories.Of("A.MSI"));
        Assert.True(Categories.IsProgram("A.INI"));
    }
}
