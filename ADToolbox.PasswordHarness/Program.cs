using System;
using ADToolbox.Core.Services;

var passwordService = new PasswordResetService();
const int passwordLength = 18;
const int sampleCount = 100;

Console.WriteLine($"Generating {sampleCount} sample passwords (length: {passwordLength})...");
Console.WriteLine(new string('-', 72));

for (int i = 1; i <= sampleCount; i++)
{
    string password = passwordService.GeneratePassword(passwordLength);
    Console.WriteLine($"{i,3}: {password}");
}

Console.WriteLine(new string('-', 72));
Console.WriteLine("Done.");
