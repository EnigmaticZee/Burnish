using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Burnish.Windows
{
    /// <summary>The few calls Burnish needs from the SQLite that ships with Windows. Read only.</summary>
    sealed class Database : IDisposable
    {
        IntPtr handle;

        public Database(string path)
        {
            const int readOnly = 1;
            if (sqlite3_open_v2(Utf8(path), out handle, readOnly, IntPtr.Zero) != 0)
            {
                string why = Error();
                Dispose();
                throw new InvalidDataException("Couldn't open the catalogue: " + why);
            }
        }

        /// <summary>Runs a query and returns its rows. Values are long, string, byte[] or null.</summary>
        public List<object[]> Query(string sql, params object[] values)
        {
            if (sqlite3_prepare_v2(handle, Utf8(sql), -1, out IntPtr statement, IntPtr.Zero) != 0)
                throw new InvalidDataException("The catalogue isn't in the expected form: " + Error());
            try
            {
                for (int i = 0; i < values.Length; i++)
                {
                    int result = values[i] is long number ? sqlite3_bind_int64(statement, i + 1, number)
                        : sqlite3_bind_text(statement, i + 1, Utf8((string)values[i]), -1, new IntPtr(-1));
                    if (result != 0) throw new InvalidDataException(Error());
                }
                var rows = new List<object[]>();
                int step;
                while ((step = sqlite3_step(statement)) == 100)
                {
                    var row = new object[sqlite3_column_count(statement)];
                    for (int i = 0; i < row.Length; i++) row[i] = Column(statement, i);
                    rows.Add(row);
                }
                if (step != 101) throw new InvalidDataException("Couldn't read the catalogue: " + Error());
                return rows;
            }
            finally { sqlite3_finalize(statement); }
        }

        static object Column(IntPtr statement, int i)
        {
            int type = sqlite3_column_type(statement, i);
            if (type == 5) return null;
            if (type == 1) return sqlite3_column_int64(statement, i);
            IntPtr data = type == 4 ? sqlite3_column_blob(statement, i) : sqlite3_column_text(statement, i);
            var bytes = new byte[sqlite3_column_bytes(statement, i)];
            if (bytes.Length > 0) Marshal.Copy(data, bytes, 0, bytes.Length);
            return type == 4 ? (object)bytes : Encoding.UTF8.GetString(bytes);
        }

        string Error() => handle == IntPtr.Zero ? "no database" : Marshal.PtrToStringUni(sqlite3_errmsg16(handle));

        static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

        public void Dispose()
        {
            if (handle != IntPtr.Zero) sqlite3_close(handle);
            handle = IntPtr.Zero;
        }

        const string Library = "winsqlite3.dll";
        [DllImport(Library)] static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Library)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Library)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(Library)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport(Library)] static extern int sqlite3_bind_text(IntPtr statement, int index, byte[] text, int length, IntPtr copy);
        [DllImport(Library)] static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
        [DllImport(Library)] static extern int sqlite3_step(IntPtr statement);
        [DllImport(Library)] static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Library)] static extern int sqlite3_column_count(IntPtr statement);
        [DllImport(Library)] static extern int sqlite3_column_type(IntPtr statement, int index);
        [DllImport(Library)] static extern int sqlite3_column_bytes(IntPtr statement, int index);
        [DllImport(Library)] static extern long sqlite3_column_int64(IntPtr statement, int index);
        [DllImport(Library)] static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
        [DllImport(Library)] static extern IntPtr sqlite3_column_blob(IntPtr statement, int index);
    }
}
