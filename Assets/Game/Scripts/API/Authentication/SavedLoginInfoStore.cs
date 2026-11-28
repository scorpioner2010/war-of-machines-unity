using System;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace RAV.Scripts.API.Authentication
{
    public readonly struct SavedLoginInfo
    {
        public SavedLoginInfo(string login, string password)
        {
            Login = login ?? string.Empty;
            Password = password ?? string.Empty;
        }

        public string Login { get; }
        public string Password { get; }
        public bool HasValues => !string.IsNullOrEmpty(Login) && !string.IsNullOrEmpty(Password);
    }

    public static class SavedLoginInfoStore
    {
        private const string SaveLoginInfoKey = "Auth.SaveLoginInfo";
        private const string LoginKey = "Auth.SavedLogin";
        private const string PasswordKey = "Auth.SavedPassword";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("RAV.Auth.SavedLoginInfo.v1");

        public static bool IsEnabled => PlayerPrefs.GetInt(SaveLoginInfoKey, 0) == 1;

        public static void SetEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(SaveLoginInfoKey, enabled ? 1 : 0);
            if (!enabled)
            {
                ClearStoredValues();
            }

            PlayerPrefs.Save();
        }

        public static SavedLoginInfo Load()
        {
            if (!IsEnabled)
            {
                return default;
            }

            string login = PlayerPrefs.GetString(LoginKey, string.Empty);
            string protectedPassword = PlayerPrefs.GetString(PasswordKey, string.Empty);
            if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(protectedPassword))
            {
                return default;
            }

            try
            {
                byte[] encryptedBytes = Convert.FromBase64String(protectedPassword);
                byte[] passwordBytes = Unprotect(encryptedBytes);
                string password = Encoding.UTF8.GetString(passwordBytes);
                return new SavedLoginInfo(login, password);
            }
            catch (Exception exception)
            {
                ClearStoredValues();
                PlayerPrefs.Save();
                Debug.LogWarning($"Saved login information was discarded because it could not be decrypted: {exception.GetType().Name}");
                return default;
            }
        }

        public static bool Save(string login, string password)
        {
            if (!IsEnabled || string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            {
                Clear();
                return false;
            }

            try
            {
                byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
                byte[] encryptedBytes = Protect(passwordBytes);

                PlayerPrefs.SetString(LoginKey, login);
                PlayerPrefs.SetString(PasswordKey, Convert.ToBase64String(encryptedBytes));
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception exception)
            {
                Clear();
                Debug.LogWarning($"Saved login information was not persisted because protected storage is unavailable: {exception.GetType().Name}");
                return false;
            }
        }

        public static void Clear()
        {
            ClearStoredValues();
            PlayerPrefs.Save();
        }

        private static void ClearStoredValues()
        {
            PlayerPrefs.DeleteKey(LoginKey);
            PlayerPrefs.DeleteKey(PasswordKey);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int Size;
            public IntPtr Data;
        }

        [DllImport("Crypt32.dll", SetLastError = true)]
        private static extern bool CryptProtectData(
            ref DataBlob dataIn,
            string description,
            ref DataBlob optionalEntropy,
            IntPtr reserved,
            IntPtr prompt,
            int flags,
            out DataBlob dataOut);

        [DllImport("Crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(
            ref DataBlob dataIn,
            IntPtr description,
            ref DataBlob optionalEntropy,
            IntPtr reserved,
            IntPtr prompt,
            int flags,
            out DataBlob dataOut);

        [DllImport("Kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static byte[] Protect(byte[] value)
        {
            return Transform(value, true);
        }

        private static byte[] Unprotect(byte[] value)
        {
            return Transform(value, false);
        }

        private static byte[] Transform(byte[] value, bool protect)
        {
            DataBlob input = CreateBlob(value);
            DataBlob entropy = CreateBlob(Entropy);
            DataBlob output = default;

            try
            {
                bool succeeded = protect
                    ? CryptProtectData(ref input, "RAV saved login information", ref entropy, IntPtr.Zero, IntPtr.Zero, 0, out output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, 0, out output);
                if (!succeeded)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                byte[] result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally
            {
                FreeBlob(input);
                FreeBlob(entropy);
                if (output.Data != IntPtr.Zero)
                {
                    LocalFree(output.Data);
                }
            }
        }

        private static DataBlob CreateBlob(byte[] value)
        {
            DataBlob blob = new DataBlob
            {
                Size = value.Length,
                Data = Marshal.AllocHGlobal(value.Length)
            };
            Marshal.Copy(value, 0, blob.Data, value.Length);
            return blob;
        }

        private static void FreeBlob(DataBlob blob)
        {
            if (blob.Data != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(blob.Data);
            }
        }
    }
}
