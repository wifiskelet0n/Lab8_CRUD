using System;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Lab8_CRUD
{
    public partial class Form1 : Form
    {
        // ВАЖНО: Убедитесь, что имя сервера точное. 
        // Если не работает, попробуйте заменить на @".\SQLEXPRESS02" или @"(local)\SQLEXPRESS02"
        private readonly string masterConnectionString =
            @"Data Source=LARIN-VIVOBOOK\SQLEXPRESS02;Initial Catalog=master;Integrated Security=True";

        private readonly string connectionString =
            @"Data Source=LARIN-VIVOBOOK\SQLEXPRESS02;Initial Catalog=StudentsDB;Integrated Security=True";

        private int selectedId = 0;
        private DataTable lastSnapshot = null;

        public Form1()
        {
            InitializeComponent();

            // Привязка обработчиков
            this.Load += Form1_Load;
            dataGridViewStudents.SelectionChanged += dataGridViewStudents_SelectionChanged;

            // Кнопки CRUD
            buttonAdd.Click += buttonAdd_Click;
            buttonUpdate.Click += buttonUpdate_Click;
            buttonDelete.Click += buttonDelete_Click;
            buttonClear.Click += buttonClear_Click;

            // Поиск (привязываем, если кнопка есть на форме)
            if (buttonSearch != null)
            {
                buttonSearch.Click += buttonSearch_Click;
            }

            // Экспорт и отмена (если добавлены)
            // buttonExportCsv.Click += buttonExportCsv_Click;
            // buttonUndo.Click += buttonUndo_Click;
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            EnsureDatabaseCreated();
            LoadStudents(); // Загружаем без фильтра
            UpdateStatus();
        }

        private void EnsureDatabaseCreated()
        {
            try
            {
                // 1. Создаем базу данных
                using (var masterConn = new SqlConnection(masterConnectionString))
                {
                    masterConn.Open();
                    string createDbSql = "IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = 'StudentsDB') CREATE DATABASE StudentsDB;";
                    using (var cmd = new SqlCommand(createDbSql, masterConn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }

                // 2. Создаем таблицу
                using (var conn = new SqlConnection(connectionString))
                {
                    conn.Open();
                    string createTableSql = @"
                        IF NOT EXISTS (SELECT * FROM sys.objects WHERE object_id = OBJECT_ID(N'[dbo].[Students]') AND type in (N'U'))
                        BEGIN
                            CREATE TABLE [dbo].[Students](
                                [Id] [int] IDENTITY(1,1) NOT NULL PRIMARY KEY,
                                [FullName] [nvarchar](100) NOT NULL,
                                [Age] [int] NOT NULL,
                                [GroupName] [nvarchar](50) NOT NULL,
                                [AverageGrade] [decimal](3, 2) NOT NULL
                            );
                        END";
                    using (var cmd = new SqlCommand(createTableSql, conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка при инициализации базы данных:\n" + ex.Message, "Критическая ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- ЗАГРУЗКА ДАННЫХ С ПОИСКОМ (READ) ----------
        // Добавлен параметр searchString для фильтрации
        private void LoadStudents(string searchString = "")
        {
            try
            {
                using (var conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    string query = "SELECT Id, FullName, Age, GroupName, AverageGrade FROM Students";

                    // Если в поиске что-то есть, добавляем условие WHERE
                    if (!string.IsNullOrWhiteSpace(searchString))
                    {
                        query += " WHERE FullName LIKE @search";
                    }

                    query += " ORDER BY Id";

                    using (var cmd = new SqlCommand(query, conn))
                    {
                        if (!string.IsNullOrWhiteSpace(searchString))
                        {
                            // Ищем вхождение строки (например, "петров" найдет "Петрова Анна")
                            cmd.Parameters.AddWithValue("@search", "%" + searchString.Trim() + "%");
                        }

                        using (var adapter = new SqlDataAdapter(cmd))
                        {
                            var table = new DataTable();
                            adapter.Fill(table);

                            // ВАЖНО: Очищаем перед привязкой (на всякий случай)
                            dataGridViewStudents.DataSource = null;
                            dataGridViewStudents.DataSource = table;

                            if (dataGridViewStudents.Columns.Count > 0)
                            {
                                dataGridViewStudents.Columns["Id"].Visible = false;
                                dataGridViewStudents.Columns["FullName"].HeaderText = "ФИО";
                                dataGridViewStudents.Columns["Age"].HeaderText = "Возраст";
                                dataGridViewStudents.Columns["GroupName"].HeaderText = "Группа";
                                dataGridViewStudents.Columns["AverageGrade"].HeaderText = "Средний балл";
                            }
                        }
                    }
                }
                selectedId = 0;
                UpdateStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка загрузки данных:\n" + ex.Message + "\n\nПроверьте подключение к серверу.", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- ОБРАБОТЧИК КНОПКИ ПОИСКА ----------
        private void buttonSearch_Click(object sender, EventArgs e)
        {
            // Вызываем загрузку с текстом из поля поиска
            // Вам нужно убедиться, что на форме есть TextBox с именем textBoxSearch
            if (textBoxSearch != null)
            {
                LoadStudents(textBoxSearch.Text);
                labelStatus.Text = "Выполнен поиск";
            }
        }

        // ---------- ВЫБОР СТРОКИ ----------
        private void dataGridViewStudents_SelectionChanged(object sender, EventArgs e)
        {
            if (dataGridViewStudents.CurrentRow == null) return;

            var row = dataGridViewStudents.CurrentRow;
            // Если таблица пуста (нет ячеек с Id), выходим
            if (row.Cells["Id"].Value == null || row.Cells["Id"].Value == DBNull.Value) return;

            selectedId = Convert.ToInt32(row.Cells["Id"].Value);
            textBoxName.Text = row.Cells["FullName"].Value?.ToString() ?? "";
            numericAge.Value = Convert.ToDecimal(row.Cells["Age"].Value ?? 15);
            textBoxGroup.Text = row.Cells["GroupName"].Value?.ToString() ?? "";
            numericGrade.Value = Convert.ToDecimal(row.Cells["AverageGrade"].Value ?? 0);
        }

        // ---------- CREATE ----------
        private void buttonAdd_Click(object sender, EventArgs e)
        {
            if (!ValidateInput()) return;

            try
            {
                using (var conn = new SqlConnection(connectionString))
                {
                    conn.Open();

                    using (var check = new SqlCommand("SELECT COUNT(*) FROM Students WHERE FullName = @name", conn))
                    {
                        check.Parameters.AddWithValue("@name", textBoxName.Text.Trim());
                        int count = (int)check.ExecuteScalar();
                        if (count > 0)
                        {
                            MessageBox.Show("Студент с таким ФИО уже существует!", "Дубликат", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }

                    SaveSnapshot();

                    using (var cmd = new SqlCommand(
                        @"INSERT INTO Students (FullName, Age, GroupName, AverageGrade)
                          VALUES (@name, @age, @group, @grade)", conn))
                    {
                        cmd.Parameters.AddWithValue("@name", textBoxName.Text.Trim());
                        cmd.Parameters.AddWithValue("@age", (int)numericAge.Value);
                        cmd.Parameters.AddWithValue("@group", textBoxGroup.Text.Trim());
                        cmd.Parameters.AddWithValue("@grade", numericGrade.Value);

                        cmd.ExecuteNonQuery();
                    }
                }

                ClearInputs();
                LoadStudents(); // Сбрасываем поиск, чтобы увидеть добавленного
                if (textBoxSearch != null) textBoxSearch.Text = ""; // Очищаем поле поиска
                labelStatus.Text = "Студент добавлен";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка добавления:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- UPDATE ----------
        private void buttonUpdate_Click(object sender, EventArgs e)
        {
            if (selectedId == 0)
            {
                MessageBox.Show("Выберите студента в таблице для редактирования.", "Внимание", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!ValidateInput()) return;

            try
            {
                SaveSnapshot();

                using (var conn = new SqlConnection(connectionString))
                using (var cmd = new SqlCommand(
                    @"UPDATE Students
                      SET FullName = @name, Age = @age, GroupName = @group, AverageGrade = @grade
                      WHERE Id = @id", conn))
                {
                    cmd.Parameters.AddWithValue("@name", textBoxName.Text.Trim());
                    cmd.Parameters.AddWithValue("@age", (int)numericAge.Value);
                    cmd.Parameters.AddWithValue("@group", textBoxGroup.Text.Trim());
                    cmd.Parameters.AddWithValue("@grade", numericGrade.Value);
                    cmd.Parameters.AddWithValue("@id", selectedId);

                    conn.Open();
                    int rows = cmd.ExecuteNonQuery();
                    if (rows == 0)
                        MessageBox.Show("Запись не найдена (возможно, уже удалена).", "Внимание", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                LoadStudents();
                if (textBoxSearch != null) textBoxSearch.Text = "";
                labelStatus.Text = "Данные обновлены";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка обновления:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- DELETE ----------
        private void buttonDelete_Click(object sender, EventArgs e)
        {
            if (selectedId == 0)
            {
                MessageBox.Show("Выберите студента для удаления.", "Внимание", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var confirm = MessageBox.Show($"Удалить студента «{textBoxName.Text}»?", "Подтверждение удаления", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            try
            {
                SaveSnapshot();

                using (var conn = new SqlConnection(connectionString))
                using (var cmd = new SqlCommand("DELETE FROM Students WHERE Id = @id", conn))
                {
                    cmd.Parameters.AddWithValue("@id", selectedId);
                    conn.Open();
                    cmd.ExecuteNonQuery();
                }

                ClearInputs();
                LoadStudents();
                if (textBoxSearch != null) textBoxSearch.Text = "";
                labelStatus.Text = "Студент удалён";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка удаления:\n" + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- ОЧИСТКА ----------
        private void buttonClear_Click(object sender, EventArgs e)
        {
            ClearInputs();
            labelStatus.Text = "Поля очищены";
        }

        private void ClearInputs()
        {
            textBoxName.Text = "";
            numericAge.Value = 15;
            textBoxGroup.Text = "";
            numericGrade.Value = 0;
            selectedId = 0;
            dataGridViewStudents.ClearSelection();
        }

        // ---------- ВАЛИДАЦИЯ ----------
        private bool ValidateInput()
        {
            if (string.IsNullOrWhiteSpace(textBoxName.Text))
            {
                MessageBox.Show("Поле «ФИО» не может быть пустым.", "Валидация", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                textBoxName.Focus();
                return false;
            }
            if (textBoxName.Text.Trim().Length < 3)
            {
                MessageBox.Show("ФИО слишком короткое (минимум 3 символа).", "Валидация", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (string.IsNullOrWhiteSpace(textBoxGroup.Text))
            {
                MessageBox.Show("Поле «Группа» не может быть пустым.", "Валидация", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                textBoxGroup.Focus();
                return false;
            }
            return true;
        }

        // ---------- СТАТУС + СЧЁТЧИК ----------
        private void UpdateStatus()
        {
            int count = 0;
            try
            {
                using (var conn = new SqlConnection(connectionString))
                using (var cmd = new SqlCommand("SELECT COUNT(*) FROM Students", conn))
                {
                    conn.Open();
                    count = (int)cmd.ExecuteScalar();
                }
            }
            catch { }

            string baseText = labelStatus.Text;
            int pipeIndex = baseText.IndexOf('|');
            if (pipeIndex > 0) baseText = baseText.Substring(0, pipeIndex).Trim();

            labelStatus.Text = $"{baseText} | Всего студентов: {count}";
        }

        // ---------- СНИМОК И ОТМЕНА (Оставлены без изменений) ----------
        private void SaveSnapshot()
        {
            try
            {
                using (var conn = new SqlConnection(connectionString))
                using (var cmd = new SqlCommand("SELECT Id, FullName, Age, GroupName, AverageGrade FROM Students ORDER BY Id", conn))
                using (var adapter = new SqlDataAdapter(cmd))
                {
                    var t = new DataTable();
                    adapter.Fill(t);
                    lastSnapshot = t;
                }
            }
            catch { }
        }

        private void buttonExport_Click(object sender, EventArgs e)
        {

            // Проверяем, есть ли данные для экспорта
            if (dataGridViewStudents.Rows.Count == 0)
            {
                MessageBox.Show("Нет данных для экспорта.", "Предупреждение", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Диалог сохранения файла
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "CSV файлы (*.csv)|*.csv|Все файлы (*.*)|*.*";
                sfd.Title = "Сохранить как CSV";
                sfd.FileName = "Экспорт_данных.csv";

                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        // Используем StreamWriter для записи файла
                        // new UTF8Encoding(true) добавляет BOM, чтобы Excel корректно открывал кириллицу
                        using (StreamWriter sw = new StreamWriter(sfd.FileName, false, new UTF8Encoding(true)))
                        {
                            // 1. Записываем заголовки столбцов
                            for (int i = 0; i < dataGridViewStudents.Columns.Count; i++)
                            {
                                sw.Write(dataGridViewStudents.Columns[i].HeaderText);
                                if (i < dataGridViewStudents.Columns.Count - 1)
                                    sw.Write(",");
                            }
                            sw.WriteLine();

                            // 2. Записываем строки с данными
                            foreach (DataGridViewRow row in dataGridViewStudents.Rows)
                            {
                                // Пропускаем пустую строку, которая всегда есть в конце DataGridView
                                if (row.IsNewRow) continue;

                                for (int i = 0; i < dataGridViewStudents.Columns.Count; i++)
                                {
                                    // Получаем значение ячейки, если null — пустая строка
                                    string cellValue = row.Cells[i].Value?.ToString() ?? "";

                                    // Простая защита: если в тексте есть запятая, оборачиваем в кавычки
                                    if (cellValue.Contains(","))
                                    {
                                        cellValue = "\"" + cellValue + "\"";
                                    }

                                    sw.Write(cellValue);
                                    if (i < dataGridViewStudents.Columns.Count - 1)
                                        sw.Write(",");
                                }
                                sw.WriteLine();
                            }
                        }

                        MessageBox.Show("Данные успешно экспортированы!", "Успех", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Ошибка при экспорте: {ex.Message}", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        
        }
    }
    }
