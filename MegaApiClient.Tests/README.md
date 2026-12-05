# Mega accounts for integration tests

Integration tests run against real Mega accounts and require a specific storage layout.
This layout is described in the `Data/inputs.json` file and is created by the `Initialize-TestAccounts.ps1` script.

### Layout
```
    +-Root
    |   +-SharedFolder                          (Outgoing Share)
    |       |-SharedFile.jpg
    |       +-SharedSubFolder
    |           |-SharedFileUpSideDown.jpg
    |-SampleZipFile.zip
    +-Trash
    +-Inbox
    +-Contacts
      +-SharedRemoteFolder                      (Incoming Share)
        |-SharedRemoteFile.jpg
        +-SharedRemoteSubFolder
          |-SharedRemoteSubFile.jpg
          +-SharedRemoteSubSubFolder
```

### How to (re)create the accounts

Mega closes the accounts that are not used for a long time. When this happens:

1. Create two accounts on https://mega.nz and confirm their email addresses
   - the main account, used by the tests
   - a secondary account, sharing `SharedRemoteFolder` with the main account
2. Install [MEGAcmd](https://mega.io/cmd) (`scoop install megacmd`) and PowerShell 7+
3. Run the script (any session opened in MEGAcmd is logged out)
   ```
   ./Initialize-TestAccounts.ps1 -Account [ACCOUNT1] -Password [PASSWORD1] -ShareAccount [ACCOUNT2] -SharePassword [PASSWORD2]
   ```
4. Commit the updated `Data/inputs.json` file
5. Update the `MEGAAPICLIENT_PASSWORD` secret of the GitHub repository with the password of the main account

The script can be run again on existing accounts to restore the layout.

### How to run the tests

The password of the main account is read from the `MEGAAPICLIENT_PASSWORD` environment variable.
```
$env:MEGAAPICLIENT_PASSWORD = '[PASSWORD1]'
dotnet test --project ./MegaApiClient.Tests/
```
