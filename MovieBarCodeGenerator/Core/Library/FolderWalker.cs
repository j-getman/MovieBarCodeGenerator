//Copyright 2026 MovieBarCodeGenerator contributors

//This file is part of MovieBarCodeGenerator.

//This program is free software: you can redistribute it and/or modify
//it under the terms of the GNU General Public License as published by
//the Free Software Foundation, either version 3 of the License, or
//(at your option) any later version.

//This program is distributed in the hope that it will be useful,
//but WITHOUT ANY WARRANTY; without even the implied warranty of
//MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//GNU General Public License for more details.

//You should have received a copy of the GNU General Public License
//along with this program.  If not, see <http://www.gnu.org/licenses/>.


using System.Collections.Generic;
using System.Threading;

namespace MovieBarCodeGenerator.Core.Library;

/// <summary>
/// Lists the videos of a folder. Read only: nothing below the folder is ever created, renamed or changed.
/// </summary>
public static class FolderWalker
{
    private const int MaxDepth = 12;

    public static LibraryPlan Scan(string folder, LibraryScanner scanner = null, CancellationToken cancellationToken = default)
    {
        var root = new DirectoryInfo(Path.GetFullPath(folder.Trim().Trim('"')));
        if (!root.Exists)
        {
            throw new DirectoryNotFoundException($"The folder '{root.FullName}' cannot be opened. "
                + "For a network share, check that the server is on and that you can open the folder in Explorer.");
        }

        var files = new List<MediaFile>();
        var problems = new List<string>();
        Walk(root, "", 0, files, problems, cancellationToken);

        // A drive or share root has no useful name.
        var name = root.Parent == null ? "" : root.Name;
        var parentName = root.Parent?.Parent == null ? "" : root.Parent.Name;
        var plan = (scanner ?? new LibraryScanner()).Scan(name, parentName, files);
        plan.Root = root.FullName;
        plan.Problems.AddRange(problems);
        return plan;
    }

    private static void Walk(DirectoryInfo folder, string relative, int depth, List<MediaFile> files, List<string> problems, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FileSystemInfo[] entries;
        try
        {
            entries = folder.GetFileSystemInfos();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            // PathTooLongException is an IOException.
            problems.Add($"Folder not read: {folder.FullName} ({Explain(ex)})");
            return;
        }

        foreach (var entry in entries)
        {
            // Hidden metadata folders of media servers and NAS systems, recycle bins...
            if (entry.Name.StartsWith(".") || entry.Name.StartsWith("@") || entry.Name.StartsWith("$") || entry.Name.StartsWith("#"))
                continue;

            var path = relative.Length == 0 ? entry.Name : relative + "/" + entry.Name;
            try
            {
                if (entry is DirectoryInfo child)
                {
                    if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                        problems.Add($"Linked folder not followed: {child.FullName}");
                    else if (depth >= MaxDepth)
                        problems.Add($"Folder too deep, not read: {child.FullName}");
                    else
                        Walk(child, path, depth + 1, files, problems, cancellationToken);
                }
                else if (entry is FileInfo file && MediaNames.IsVideo(file.Name))
                {
                    files.Add(new MediaFile { RelativePath = path, FullPath = file.FullName, Size = file.Length });
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                problems.Add($"Not read: {path} ({Explain(ex)})");
            }
        }
    }

    public static string Explain(Exception ex) => ex is PathTooLongException
        ? "the path is too long: enable long paths in Windows or move the files higher up"
        : ex.Message;
}
