using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ConsoleApp1
{

    public abstract class FileSystemItem
    {
        public string Name { get; set; }

        protected FileSystemItem(string name)
        {
            Name = name;
        }

        public abstract long GetSize();
        public abstract FileSystemItem Clone();

        public virtual void Add(FileSystemItem item)
        {
            throw new InvalidOperationException("Cannot add child to a file.");
        }

        public virtual void Remove(FileSystemItem item)
        {
            throw new InvalidOperationException("Cannot remove child from a file.");
        }

        public virtual FileSystemItem GetChild(int index)
        {
            throw new InvalidOperationException("File has no children.");
        }

        public virtual IReadOnlyList<FileSystemItem> GetChildren()
        {
            return new List<FileSystemItem>().AsReadOnly();
        }
    }


    public class File : FileSystemItem
    {
        public long Size { get; set; }
        public byte[] Content { get; set; }

        public File(string name, long size) : base(name)
        {
            Size = size;
            Content = new byte[0];
        }

        public File(string name, byte[] content) : base(name)
        {
            Content = content ?? new byte[0];
            Size = Content.Length;
        }

        public override long GetSize() => Size;

        public override FileSystemItem Clone()
        {
            byte[] contentCopy = new byte[Content.Length];
            Array.Copy(Content, contentCopy, Content.Length);
            var copy = new File(Name, contentCopy);
            copy.Size = Size;
            return copy;
        }
    }


    public class Folder : FileSystemItem
    {
        private readonly List<FileSystemItem> _children = new List<FileSystemItem>();

        public Folder(string name) : base(name) { }

        public override long GetSize()
        {
            long total = 0;
            foreach (var child in _children)
                total += child.GetSize();
            return total;
        }

        public override void Add(FileSystemItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            _children.Add(item);
        }

        public override void Remove(FileSystemItem item)
        {
            _children.Remove(item);
        }

        public override FileSystemItem GetChild(int index)
        {
            return _children[index];
        }

        public override IReadOnlyList<FileSystemItem> GetChildren()
        {
            return _children.AsReadOnly();
        }

        public override FileSystemItem Clone()
        {
            var clone = new Folder(Name);
            foreach (var child in _children)
            {
                clone.Add(child.Clone());
            }
            return clone;
        }
    }


    public interface IFileSystem
    {
        List<string> ListItems(string path);
        byte[] ReadFile(string path);
        void WriteFile(string path, byte[] data);
        void DeleteItem(string path);
        bool IsDirectory(string path);
        bool Exists(string path);
    }


    public class CompositeFileSystemAdapter : IFileSystem
    {
        private readonly FileSystemItem _root;

        public CompositeFileSystemAdapter(FileSystemItem root)
        {
            _root = root ?? throw new ArgumentNullException(nameof(root));
        }

        private FileSystemItem GetItemByPath(string path, out FileSystemItem parent, out string itemName)
        {
            parent = null;
            itemName = null;
            var parts = path.Trim('/').Split('/');
            if (parts.Length == 0 || parts[0] != _root.Name)
                throw new ArgumentException($"Path must start with root name '{_root.Name}'");

            FileSystemItem current = _root;
            for (int i = 1; i < parts.Length; i++)
            {
                var part = parts[i];
                var children = current.GetChildren();
                FileSystemItem found = null;
                foreach (var c in children)
                    if (c.Name == part) { found = c; break; }

                if (found == null)
                    throw new FileNotFoundException($"Item '{part}' not found in path '{path}'");
                if (i == parts.Length - 1)
                {
                    parent = current;
                    itemName = part;
                    return found;
                }
                if (!(found is Folder))
                    throw new InvalidOperationException($"'{part}' is not a folder");
                current = found;
            }
            if (parts.Length == 1)
            {
                parent = null;
                itemName = _root.Name;
                return _root;
            }
            throw new ArgumentException("Invalid path");
        }

        private FileSystemItem GetItemByPath(string path)
        {
            return GetItemByPath(path, out _, out _);
        }

        public List<string> ListItems(string path)
        {
            var item = GetItemByPath(path);
            if (item is Folder folder)
            {
                var result = new List<string>();
                foreach (var child in folder.GetChildren())
                    result.Add(child.Name);
                return result;
            }
            throw new InvalidOperationException($"'{path}' is not a folder");
        }

        public byte[] ReadFile(string path)
        {
            var item = GetItemByPath(path);
            if (item is File file)
                return file.Content;
            throw new InvalidOperationException($"'{path}' is not a file");
        }

        public void WriteFile(string path, byte[] data)
        {
            var parts = path.Trim('/').Split('/');
            if (parts.Length < 2) throw new ArgumentException("Invalid file path");

            var folderPath = string.Join("/", parts, 0, parts.Length - 1);
            var fileName = parts[parts.Length - 1];

            FileSystemItem parent;
            try
            {
                parent = GetItemByPath("/" + folderPath);
            }
            catch (FileNotFoundException)
            {
                parent = CreateFolders(folderPath);
            }

            if (!(parent is Folder parentFolder))
                throw new InvalidOperationException($"Parent of '{path}' is not a folder");

            FileSystemItem existing = null;
            foreach (var child in parentFolder.GetChildren())
                if (child.Name == fileName) { existing = child; break; }

            if (existing is File existingFile)
            {
                existingFile.Content = data;
                existingFile.Size = data.Length;
            }
            else
            {
                var newFile = new File(fileName, data);
                parentFolder.Add(newFile);
            }
        }

        private Folder CreateFolders(string path)
        {
            var parts = path.Trim('/').Split('/');
            if (parts[0] != _root.Name)
                throw new ArgumentException("Path must start with root");

            FileSystemItem current = _root;
            for (int i = 1; i < parts.Length; i++)
            {
                var part = parts[i];
                FileSystemItem next = null;
                foreach (var child in current.GetChildren())
                    if (child.Name == part) { next = child; break; }

                if (next == null)
                {
                    var newFolder = new Folder(part);
                    current.Add(newFolder);
                    current = newFolder;
                }
                else if (next is Folder f)
                {
                    current = f;
                }
                else
                {
                    throw new InvalidOperationException($"Cannot create folder '{part}' over existing file");
                }
            }
            return (Folder)current;
        }

        public void DeleteItem(string path)
        {
            var item = GetItemByPath(path, out var parent, out var itemName);
            if (parent == null)
                throw new InvalidOperationException("Cannot delete root item");
            if (parent is Folder parentFolder)
                parentFolder.Remove(item);
            else
                throw new InvalidOperationException("Parent is not a folder");
        }

        public bool IsDirectory(string path)
        {
            try
            {
                var item = GetItemByPath(path);
                return item is Folder;
            }
            catch
            {
                return false;
            }
        }

        public bool Exists(string path)
        {
            try
            {
                GetItemByPath(path);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }


    public class RealFileSystemAdapter : IFileSystem
    {
        public List<string> ListItems(string path)
        {
            if (!System.IO.Directory.Exists(path))
                throw new DirectoryNotFoundException($"Directory '{path}' not found");
            var entries = System.IO.Directory.GetFileSystemEntries(path);
            return entries.Select(Path.GetFileName).ToList();
        }

        public byte[] ReadFile(string path)
        {
            if (!System.IO.File.Exists(path))
                throw new FileNotFoundException($"File '{path}' not found");
            return System.IO.File.ReadAllBytes(path);
        }

        public void WriteFile(string path, byte[] data)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(path, data);
        }

        public void DeleteItem(string path)
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
            else if (System.IO.Directory.Exists(path))
                System.IO.Directory.Delete(path, true);
            else
                throw new FileNotFoundException($"Item '{path}' not found");
        }

        public bool IsDirectory(string path)
        {
            return System.IO.Directory.Exists(path);
        }

        public bool Exists(string path)
        {
            return System.IO.File.Exists(path) || System.IO.Directory.Exists(path);
        }
    }


    public class SyncFacade
    {
        private readonly IFileSystem _sourceFS;
        private readonly IFileSystem _targetFS;

        public SyncFacade(IFileSystem source, IFileSystem target)
        {
            _sourceFS = source ?? throw new ArgumentNullException(nameof(source));
            _targetFS = target ?? throw new ArgumentNullException(nameof(target));
        }

        public void SyncFolder(string sourcePath, string targetPath)
        {
            if (!_sourceFS.Exists(sourcePath))
                throw new DirectoryNotFoundException($"Source path '{sourcePath}' does not exist");

            EnsureDirectoryExists(targetPath);
            SyncRecursive(sourcePath, targetPath);
            Console.WriteLine($"Synchronization from '{sourcePath}' to '{targetPath}' completed.");
        }

        private void SyncRecursive(string sourcePath, string targetPath)
        {
            var items = _sourceFS.ListItems(sourcePath);
            foreach (var item in items)
            {
                var sourceItemPath = CombinePath(sourcePath, item);
                var targetItemPath = CombinePath(targetPath, item);

                if (_sourceFS.IsDirectory(sourceItemPath))
                {
                    EnsureDirectoryExists(targetItemPath);
                    SyncRecursive(sourceItemPath, targetItemPath);
                }
                else
                {
                    var data = _sourceFS.ReadFile(sourceItemPath);
                    _targetFS.WriteFile(targetItemPath, data);
                    Console.WriteLine($"Copied file: {sourceItemPath} -> {targetItemPath}");
                }
            }
        }

        private void EnsureDirectoryExists(string path)
        {
            if (_targetFS is RealFileSystemAdapter)
            {
                if (!_targetFS.Exists(path))
                    System.IO.Directory.CreateDirectory(path);
            }
            else
            {
                var keepFile = CombinePath(path, ".keep");
                if (!_targetFS.Exists(keepFile))
                {
                    _targetFS.WriteFile(keepFile, new byte[0]);
                    _targetFS.DeleteItem(keepFile);
                }
            }
        }

        private string CombinePath(string basePath, string child)
        {
            return basePath.TrimEnd('/') + "/" + child.TrimStart('/');
        }

        public void Backup(string sourcePath, string backupPath)
        {
            try
            {
                SyncFolder(sourcePath, backupPath);
                Console.WriteLine($"Backup from '{sourcePath}' to '{backupPath}' completed successfully.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Backup failed: {ex.Message}");
                throw;
            }
        }
    }


    class Program
    {
        static void Main(string[] args)
        {
            Console.WriteLine("=== Этап 1: Создание иерархии файловой системы (Composite) ===");

            var file1 = new File("document.txt", 1024);
            var file2 = new File("image.png", 2048);
            var file3 = new File("data.bin", 512);

            var root = new Folder("root");
            var docs = new Folder("docs");
            var pics = new Folder("pics");

            docs.Add(file1);
            pics.Add(file2);
            root.Add(docs);
            root.Add(pics);
            root.Add(file3);

            Console.WriteLine($"Размер корневой папки '{root.Name}': {root.GetSize()} байт");

            Console.WriteLine("\n--- Копирование папки 'docs' в 'docs_copy' ---");
            var docsCopy = docs.Clone();
            root.Add(docsCopy);
            Console.WriteLine($"Новый размер корня после копирования: {root.GetSize()} байт");

            Console.WriteLine("\n--- Удаление файла 'document.txt' из папки 'docs' ---");
            docs.Remove(file1);
            Console.WriteLine($"Размер папки 'docs' после удаления: {docs.GetSize()} байт");
            Console.WriteLine($"Размер корня: {root.GetSize()} байт");

            Console.WriteLine("\n=== Этап 2: Адаптер для Composite ===");
            var compositeAdapter = new CompositeFileSystemAdapter(root);
            Console.WriteLine("Содержимое корня (ListItems): " + string.Join(", ", compositeAdapter.ListItems("/root")));
            Console.WriteLine("Содержимое папки docs: " + string.Join(", ", compositeAdapter.ListItems("/root/docs")));
            Console.WriteLine("Размер файла /root/pics/image.png: " + compositeAdapter.ReadFile("/root/pics/image.png").Length + " байт");

            var newContent = new byte[] { 1, 2, 3, 4, 5 };
            compositeAdapter.WriteFile("/root/newfile.bin", newContent);
            Console.WriteLine("Записан новый файл /root/newfile.bin, размер: " + compositeAdapter.ReadFile("/root/newfile.bin").Length);

            Console.WriteLine("\n=== Этап 3: Фасад для синхронизации и резервного копирования ===");

            string realBackupPath = Path.Combine(Directory.GetCurrentDirectory(), "backup_root");
            if (Directory.Exists(realBackupPath))
                Directory.Delete(realBackupPath, true);
            var realFs = new RealFileSystemAdapter();

            var facade = new SyncFacade(compositeAdapter, realFs);
            Console.WriteLine("Синхронизация /root -> backup_root");
            facade.SyncFolder("/root", realBackupPath);

            Console.WriteLine("\nСодержимое реальной резервной копии:");
            PrintDirectoryTree(realBackupPath, realFs);

            Console.WriteLine("\nРезервное копирование (Backup) той же папки в другое место:");
            string secondBackup = Path.Combine(Directory.GetCurrentDirectory(), "backup_root2");
            facade.Backup("/root", secondBackup);

            Console.WriteLine("\nРабота завершена.");
        }

        static void PrintDirectoryTree(string path, IFileSystem fs, int indent = 0)
        {
            if (!fs.Exists(path)) return;
            var prefix = new string(' ', indent * 2);
            Console.WriteLine($"{prefix}[{System.IO.Path.GetFileName(path)}]");
            foreach (var item in fs.ListItems(path))
            {
                var fullPath = path.TrimEnd('/') + "/" + item;
                if (fs.IsDirectory(fullPath))
                    PrintDirectoryTree(fullPath, fs, indent + 1);
                else
                    Console.WriteLine($"{prefix}  {item}");
            }
        }
    }
}