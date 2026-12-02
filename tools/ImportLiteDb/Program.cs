using System.IO.Compression;
using System.Text;
using LiteDB;
using UniLibrary.Import;

if (args.Length != 2 || !File.Exists(args[0]) || !args[1].EndsWith(".sql.gz",StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Usage: ImportLiteDb <existing Unilab.db> <new data.sql.gz>");
    return 2;
}
string output = Path.GetFullPath(args[1]);
string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
try
{
    using var legacy = new LiteDatabase(new ConnectionString { Filename = Path.GetFullPath(args[0]), ReadOnly = true });
    if (!legacy.CollectionExists("books") && !legacy.CollectionExists("users"))
        throw new InvalidDataException("The source contains neither a books nor a users collection.");
    using (var file = File.Open(temporary,FileMode.CreateNew))
    using (var zip = new GZipStream(file,CompressionLevel.Optimal))
    using (var sql = new StreamWriter(zip,new UTF8Encoding(false)))
        new LibraryExport(legacy,sql).Write();
    File.Move(temporary,output,overwrite:false);
    Console.WriteLine("PostgreSQL data script saved. It checks every attachment when loaded into an empty UniLib schema.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
finally
{
    if (File.Exists(temporary)) File.Delete(temporary);
}
