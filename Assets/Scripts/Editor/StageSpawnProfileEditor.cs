using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(StageSpawnProfile))]
public class StageSpawnProfileEditor : Editor
{
    private const string WaveSpawnsCsvPropertyName = "waveSpawnsCsv";
    private const string WaveSpawnsPropertyName = "waveSpawns";
    private const string TimedSpawnsCsvPropertyName = "timedSpawnsCsv";
    private const string TimedSpawnsPropertyName = "timedSpawns";
    private const string MonsterGroupsPropertyName = "monsterGroups";
    private const string MonsterDataPropertyName = "monsterData";
    private const string SpawnCountPropertyName = "spawnCount";
    private const string AdditionalHealthPlusPropertyName = "additionalHealthPlus";
    private bool showGeneratedWaveSpawns;
    private bool showGeneratedTimedSpawns;

    public override void OnInspectorGUI()
    {
        StageSpawnProfile profile = (StageSpawnProfile)target;
        bool isTimed = profile.PlayMode == StagePlayMode.TimedSurvival;
        serializedObject.Update();
        if (isTimed)
            DrawPropertiesExcluding(serializedObject,
                WaveSpawnsPropertyName, TimedSpawnsPropertyName,
                WaveSpawnsCsvPropertyName, "waveSpawnSegmentCountOverride",
                "targetWaveCount", "waveDurationSeconds",
                "monsterHealthIncreasePercentPerWave", "waveEvents");
        else
            DrawPropertiesExcluding(serializedObject,
                WaveSpawnsPropertyName, TimedSpawnsPropertyName,
                TimedSpawnsCsvPropertyName, "targetDurationSeconds",
                "timedMonsterHealthIncreasePercentPerMinute");
        serializedObject.ApplyModifiedProperties();

        if (isTimed)
        {
            DrawTimedSpawnInspector();
            return;
        }

        EditorGUILayout.Space(12f);
        EditorGUILayout.LabelField("Wave Spawn CSV", EditorStyles.boldLabel);

        SerializedProperty csvProperty = serializedObject.FindProperty(WaveSpawnsCsvPropertyName);
        using (new EditorGUI.DisabledScope(csvProperty == null || csvProperty.objectReferenceValue == null))
        {
            if (GUILayout.Button("Import Wave Spawns From CSV"))
            {
                ImportWaveSpawnsFromCsv(csvProperty.objectReferenceValue as TextAsset);
            }
        }

        EditorGUILayout.HelpBox(
            "CSV columns: wave, monsterId, spawnCount, additionalHealthPlus. monsterId matches a MonsterData asset name.",
            MessageType.Info);

        EditorGUILayout.Space(8f);
        showGeneratedWaveSpawns = EditorGUILayout.Foldout(
            showGeneratedWaveSpawns,
            "Generated Wave Spawns",
            true);
        if (showGeneratedWaveSpawns)
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty(WaveSpawnsPropertyName), true);
            serializedObject.ApplyModifiedProperties();
        }
    }

    private void DrawTimedSpawnInspector()
    {
        EditorGUILayout.Space(12f);
        EditorGUILayout.LabelField("Timed Spawn CSV", EditorStyles.boldLabel);
        SerializedProperty csvProperty = serializedObject.FindProperty(TimedSpawnsCsvPropertyName);
        using (new EditorGUI.DisabledScope(csvProperty == null || csvProperty.objectReferenceValue == null))
        {
            if (GUILayout.Button("Import Timed Spawns From CSV"))
                ImportTimedSpawnsFromCsv(csvProperty.objectReferenceValue as TextAsset);
        }

        EditorGUILayout.HelpBox(
            "CSV columns: timeSeconds, monsterId, spawnCount, additionalHealthPlus. "
            + "Each row spawns its monsters once when elapsed game time reaches timeSeconds. "
            + "Rows at or after the time limit do not spawn.", MessageType.Info);
        EditorGUILayout.Space(8f);
        showGeneratedTimedSpawns = EditorGUILayout.Foldout(
            showGeneratedTimedSpawns, "Timed Spawn Schedule", true);
        if (showGeneratedTimedSpawns)
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty(TimedSpawnsPropertyName), true);
            serializedObject.ApplyModifiedProperties();
        }
    }

    private void ImportTimedSpawnsFromCsv(TextAsset csvAsset)
    {
        if (csvAsset == null)
            return;

        List<string[]> records = ParseCsvRecords(csvAsset.text);
        if (records.Count == 0)
            return;

        Dictionary<string, int> header = BuildHeaderIndex(records[0]);
        if (!header.TryGetValue("timeSeconds", out int timeColumn)
            || !header.TryGetValue("monsterId", out int monsterColumn)
            || !header.TryGetValue("spawnCount", out int countColumn))
        {
            Debug.LogError("[StageSpawnProfileEditor] Timed CSV needs timeSeconds, monsterId, spawnCount.", target);
            return;
        }

        int healthColumn = header.TryGetValue("additionalHealthPlus", out int foundHealthColumn)
            ? foundHealthColumn : -1;
        Dictionary<float, List<WaveSpawnCsvRow>> rowsByTime = new();
        for (int index = 1; index < records.Count; index++)
        {
            string[] record = records[index];
            if (IsEmptyRecord(record))
                continue;

            if (!TryReadFloat(record, timeColumn, out float timeSeconds)
                || timeSeconds < 0f
                || !TryReadInt(record, countColumn, out int count)
                || count < 0)
            {
                Debug.LogError($"[StageSpawnProfileEditor] Invalid timed spawn at row {index + 1}.", target);
                return;
            }

            float healthPlus = 0f;
            if (healthColumn >= 0 && TryReadFloat(record, healthColumn, out float parsedHealth))
                healthPlus = Mathf.Max(0f, parsedHealth);
            if (!rowsByTime.TryGetValue(timeSeconds, out List<WaveSpawnCsvRow> rows))
            {
                rows = new List<WaveSpawnCsvRow>();
                rowsByTime.Add(timeSeconds, rows);
            }

            rows.Add(new WaveSpawnCsvRow(ReadString(record, monsterColumn), count, healthPlus));
        }

        if (rowsByTime.Count == 0)
            return;

        List<float> times = new(rowsByTime.Keys);
        times.Sort();
        Dictionary<string, MonsterData> monstersByName = LoadMonsterDataByName();
        foreach (float time in times)
            foreach (WaveSpawnCsvRow row in rowsByTime[time])
                if (ResolveMonsterData(row.MonsterId, monstersByName) == null)
                    return;

        serializedObject.Update();
        SerializedProperty schedule = serializedObject.FindProperty(TimedSpawnsPropertyName);
        schedule.arraySize = times.Count;
        for (int index = 0; index < times.Count; index++)
        {
            float time = times[index];
            SerializedProperty entry = schedule.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("triggerTimeSeconds").floatValue = time;
            SerializedProperty groups = entry.FindPropertyRelative(MonsterGroupsPropertyName);
            groups.arraySize = rowsByTime[time].Count;
            for (int groupIndex = 0; groupIndex < groups.arraySize; groupIndex++)
            {
                WaveSpawnCsvRow row = rowsByTime[time][groupIndex];
                SerializedProperty group = groups.GetArrayElementAtIndex(groupIndex);
                group.FindPropertyRelative(MonsterDataPropertyName).objectReferenceValue =
                    ResolveMonsterData(row.MonsterId, monstersByName);
                group.FindPropertyRelative(SpawnCountPropertyName).intValue = row.SpawnCount;
                group.FindPropertyRelative(AdditionalHealthPlusPropertyName).floatValue = row.AdditionalHealthPlus;
            }
        }

        serializedObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(target);
        AssetDatabase.SaveAssets();
        Debug.Log($"[StageSpawnProfileEditor] Imported {times.Count} timed spawn moments from {csvAsset.name}.", target);
    }

    private void ImportWaveSpawnsFromCsv(TextAsset csvAsset)
    {
        if (csvAsset == null)
        {
            Debug.LogWarning("[StageSpawnProfileEditor] Wave spawn CSV is missing.", target);
            return;
        }

        if (!TryParseWaveSpawnRows(csvAsset.text, out Dictionary<int, List<WaveSpawnCsvRow>> rowsByWave))
        {
            return;
        }

        if (rowsByWave.Count <= 0)
        {
            Debug.LogWarning("[StageSpawnProfileEditor] CSV did not contain any wave spawn rows.", target);
            return;
        }

        Dictionary<string, MonsterData> monstersByName = LoadMonsterDataByName();
        int maxWave = 0;
        foreach (int wave in rowsByWave.Keys)
        {
            maxWave = Mathf.Max(maxWave, wave);
        }

        serializedObject.Update();
        SerializedProperty waveSpawnsProperty = serializedObject.FindProperty(WaveSpawnsPropertyName);
        waveSpawnsProperty.arraySize = maxWave;

        for (int wave = 1; wave <= maxWave; wave++)
        {
            rowsByWave.TryGetValue(wave, out List<WaveSpawnCsvRow> rows);
            SerializedProperty waveProperty = waveSpawnsProperty.GetArrayElementAtIndex(wave - 1);
            SerializedProperty monsterGroupsProperty = waveProperty.FindPropertyRelative(MonsterGroupsPropertyName);
            int rowCount = rows?.Count ?? 0;
            monsterGroupsProperty.arraySize = rowCount;

            for (int rowIndex = 0; rowIndex < rowCount; rowIndex++)
            {
                WaveSpawnCsvRow row = rows[rowIndex];
                MonsterData monsterData = ResolveMonsterData(row.MonsterId, monstersByName);
                SerializedProperty groupProperty = monsterGroupsProperty.GetArrayElementAtIndex(rowIndex);
                groupProperty.FindPropertyRelative(MonsterDataPropertyName).objectReferenceValue = monsterData;
                groupProperty.FindPropertyRelative(SpawnCountPropertyName).intValue = row.SpawnCount;
                groupProperty.FindPropertyRelative(AdditionalHealthPlusPropertyName).floatValue = row.AdditionalHealthPlus;
            }
        }

        serializedObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(target);
        AssetDatabase.SaveAssets();
        Debug.Log($"[StageSpawnProfileEditor] Imported {maxWave} wave spawn rows from {csvAsset.name}.", target);
    }

    private static Dictionary<string, MonsterData> LoadMonsterDataByName()
    {
        Dictionary<string, MonsterData> monstersByName = new(StringComparer.OrdinalIgnoreCase);
        string[] guids = AssetDatabase.FindAssets("t:MonsterData");
        for (int index = 0; index < guids.Length; index++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[index]);
            MonsterData monsterData = AssetDatabase.LoadAssetAtPath<MonsterData>(path);
            if (monsterData == null || monstersByName.ContainsKey(monsterData.name))
            {
                continue;
            }

            monstersByName.Add(monsterData.name, monsterData);
        }

        return monstersByName;
    }

    private static MonsterData ResolveMonsterData(string monsterId, Dictionary<string, MonsterData> monstersByName)
    {
        if (string.IsNullOrWhiteSpace(monsterId))
        {
            return null;
        }

        if (monstersByName.TryGetValue(monsterId.Trim(), out MonsterData monsterData))
        {
            return monsterData;
        }

        Debug.LogWarning($"[StageSpawnProfileEditor] MonsterData not found for monsterId '{monsterId}'.");
        return null;
    }

    private static bool TryParseWaveSpawnRows(
        string csvText,
        out Dictionary<int, List<WaveSpawnCsvRow>> rowsByWave)
    {
        rowsByWave = new Dictionary<int, List<WaveSpawnCsvRow>>();
        List<string[]> records = ParseCsvRecords(csvText);
        if (records.Count <= 0)
        {
            Debug.LogWarning("[StageSpawnProfileEditor] CSV is empty.");
            return false;
        }

        Dictionary<string, int> header = BuildHeaderIndex(records[0]);
        if (!header.ContainsKey("wave") || !header.ContainsKey("monsterId") || !header.ContainsKey("spawnCount"))
        {
            Debug.LogError("[StageSpawnProfileEditor] CSV must include wave, monsterId, and spawnCount columns.");
            return false;
        }

        int healthPlusColumn = header.TryGetValue("additionalHealthPlus", out int column) ? column : -1;
        for (int recordIndex = 1; recordIndex < records.Count; recordIndex++)
        {
            string[] record = records[recordIndex];
            if (IsEmptyRecord(record))
            {
                continue;
            }

            if (!TryReadInt(record, header["wave"], out int wave) || wave <= 0)
            {
                Debug.LogWarning($"[StageSpawnProfileEditor] Invalid wave at CSV row {recordIndex + 1}.");
                continue;
            }

            string monsterId = ReadString(record, header["monsterId"]);
            if (!TryReadInt(record, header["spawnCount"], out int spawnCount) || spawnCount < 0)
            {
                Debug.LogWarning($"[StageSpawnProfileEditor] Invalid spawnCount at CSV row {recordIndex + 1}.");
                continue;
            }

            float additionalHealthPlus = 0f;
            if (healthPlusColumn >= 0)
            {
                TryReadFloat(record, healthPlusColumn, out additionalHealthPlus);
                additionalHealthPlus = Mathf.Max(0f, additionalHealthPlus);
            }

            if (!rowsByWave.TryGetValue(wave, out List<WaveSpawnCsvRow> waveRows))
            {
                waveRows = new List<WaveSpawnCsvRow>();
                rowsByWave.Add(wave, waveRows);
            }

            waveRows.Add(new WaveSpawnCsvRow(monsterId, spawnCount, additionalHealthPlus));
        }

        return true;
    }

    private static Dictionary<string, int> BuildHeaderIndex(string[] headerRecord)
    {
        Dictionary<string, int> header = new(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < headerRecord.Length; index++)
        {
            string columnName = headerRecord[index]?.Trim();
            if (!string.IsNullOrEmpty(columnName) && !header.ContainsKey(columnName))
            {
                header.Add(columnName, index);
            }
        }

        return header;
    }

    private static List<string[]> ParseCsvRecords(string csvText)
    {
        List<string[]> records = new();
        List<string> currentRecord = new();
        StringBuilder currentField = new();
        bool inQuotes = false;

        for (int index = 0; index < csvText.Length; index++)
        {
            char character = csvText[index];
            if (character == '"')
            {
                if (inQuotes && index + 1 < csvText.Length && csvText[index + 1] == '"')
                {
                    currentField.Append('"');
                    index++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }

                continue;
            }

            if (character == ',' && !inQuotes)
            {
                currentRecord.Add(currentField.ToString());
                currentField.Clear();
                continue;
            }

            if ((character == '\n' || character == '\r') && !inQuotes)
            {
                if (character == '\r' && index + 1 < csvText.Length && csvText[index + 1] == '\n')
                {
                    index++;
                }

                currentRecord.Add(currentField.ToString());
                currentField.Clear();
                records.Add(currentRecord.ToArray());
                currentRecord.Clear();
                continue;
            }

            currentField.Append(character);
        }

        if (currentField.Length > 0 || currentRecord.Count > 0)
        {
            currentRecord.Add(currentField.ToString());
            records.Add(currentRecord.ToArray());
        }

        return records;
    }

    private static bool IsEmptyRecord(string[] record)
    {
        for (int index = 0; index < record.Length; index++)
        {
            if (!string.IsNullOrWhiteSpace(record[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static string ReadString(string[] record, int columnIndex)
    {
        return columnIndex >= 0 && columnIndex < record.Length ? record[columnIndex].Trim() : string.Empty;
    }

    private static bool TryReadInt(string[] record, int columnIndex, out int value)
    {
        return int.TryParse(
            ReadString(record, columnIndex),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out value);
    }

    private static bool TryReadFloat(string[] record, int columnIndex, out float value)
    {
        return float.TryParse(
            ReadString(record, columnIndex),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out value);
    }

    private readonly struct WaveSpawnCsvRow
    {
        public readonly string MonsterId;
        public readonly int SpawnCount;
        public readonly float AdditionalHealthPlus;

        public WaveSpawnCsvRow(string monsterId, int spawnCount, float additionalHealthPlus)
        {
            MonsterId = monsterId;
            SpawnCount = spawnCount;
            AdditionalHealthPlus = additionalHealthPlus;
        }
    }
}
