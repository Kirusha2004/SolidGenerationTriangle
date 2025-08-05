using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Globalization;

namespace Solid7_lab
{
    public partial class MainWindow : Window
    {
        private ISldWorks swApp;              // Интерфейс для работы с SolidWorks
        private ModelDoc2 swModel;            // Текущая модель в SolidWorks
        private SketchManager swSketchManager; // Менеджер эскизов для создания 3D-чертежей
        private int stepCount = 0;            // Счетчик для именования вырезов (StepCut_)

        // Конструктор по умолчанию, инициализирует компоненты и подключение к SolidWorks
        public MainWindow()
        {
            InitializeComponent();
            radioButtonAuto.IsChecked = true;  // Устанавливаем режим "Автоматический размер" по умолчанию
            InitializeSolidWorks();
        }

        // Конструктор с передачей существующих объектов SolidWorks
        public MainWindow(ISldWorks swApp, ModelDoc2 swModel, SketchManager swSketchManager)
        {
            this.swApp = swApp;
            this.swModel = swModel;
            this.swSketchManager = swSketchManager;
            InitializeComponent();
            radioButtonAuto.IsChecked = true;

            if (swModel == null || swSketchManager == null)
            {
                MessageBox.Show("Ошибка: передана недействительная модель или менеджер эскизов!", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        // Инициализация подключения к SolidWorks и создание новой детали при необходимости
        private void InitializeSolidWorks()
        {
            try
            {
                swApp = (ISldWorks)Marshal.GetActiveObject("SldWorks.Application"); // Подключение к существующему экземпляру SolidWorks
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка подключения к SolidWorks: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
                return;
            }

            if (swApp.IActiveDoc == null)
            {
                swApp.NewPart(); // Создание новой детали, если активный документ отсутствует
            }

            swModel = (ModelDoc2)swApp.IActiveDoc2; // Получение текущей модели
            swSketchManager = (SketchManager)swModel.SketchManager; // Инициализация менеджера эскизов

            if (swModel == null || swSketchManager == null)
            {
                MessageBox.Show("Ошибка: не удалось инициализировать модель или менеджер эскизов!", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        // Обработчик события для генерации узора из треугольников
        private void GeneratePattern_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Проверка корректности ввода целых чисел для матрицы (minX, maxX, stepX, minY, maxY, stepY)
                if (!TryParseInt(textBoxMinX.Text, out int minX) || !TryParseInt(textBoxMaxX.Text, out int maxX) ||
                    !TryParseInt(textBoxStepX.Text, out int stepX) || !TryParseInt(textBoxMinY.Text, out int minY) ||
                    !TryParseInt(textBoxMaxY.Text, out int maxY) || !TryParseInt(textBoxStepY.Text, out int stepY))
                {
                    MessageBox.Show("Ошибка: некорректный ввод для целых чисел (Мин. X, Макс. X, Шаг X, Мин. Y, Макс. Y, Шаг Y). Используйте только числа.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Определение координат области в зависимости от выбранного режима
                double x1, x2, y1, y2, z1, z2;
                if (radioButtonAuto.IsChecked == true)
                {
                    // Установка фиксированных значений для автоматического режима
                    x1 = -0.025; x2 = 0.035;
                    y1 = 0.015; y2 = 0.078;
                    z1 = 0.0; z2 = 0.16;
                }
                else // Ручной режим
                {
                    // Проверка корректности ввода координат (X1, X2, Y1, Y2, Z1, Z2)
                    if (!TryParseDouble(textBoxX1.Text, out x1) || !TryParseDouble(textBoxX2.Text, out x2) ||
                        !TryParseDouble(textBoxY1.Text, out y1) || !TryParseDouble(textBoxY2.Text, out y2) ||
                        !TryParseDouble(textBoxZ1.Text, out z1) || !TryParseDouble(textBoxZ2.Text, out z2))
                    {
                        MessageBox.Show("Ошибка: некорректный ввод для координат (X1, X2, Y1, Y2, Z1, Z2). Используйте числа с точкой или запятой.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }

                // Установка начального размера треугольника
                double a;
                if (radioButtonManual.IsChecked == true)
                {
                    if (!TryParseDouble(textBoxA.Text, out double aInput))
                    {
                        MessageBox.Show("Ошибка: некорректный ввод для A. Используйте число с точкой или запятой.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                    a = aInput / 1000.0; // Преобразование размера из мм в метры
                }
                else
                {
                    a = 0.005; // Начальный размер 5 мм для автоматического режима
                }

                double z = Math.Abs(z2 - z1) / 2;  // Вычисление средней глубины для выреза
                double xRange = Math.Abs(x2 - x1);  // Диапазон по оси X
                double yRange = Math.Abs(y2 - y1);  // Диапазон по оси Y

                int minXX = minX, minYY = minY, maxXX = maxX, maxYY = maxY;

                // Корректировка шагов и границ при убывающих значениях
                if (maxX < minX && stepX > 0) { stepX *= -1; (minXX, maxXX) = (maxXX, minXX); }
                if (maxY < minY && stepY > 0) { stepY *= -1; (minYY, maxYY) = (maxYY, minYY); }

                if (stepX == 0) stepX = 1; // Установка минимального шага по X
                if (stepY == 0) stepY = 1; // Установка минимального шага по Y

                // Цикл по итерациям матрицы (nX, nY)
                for (int nY = minY, nX = minX; true; nY += stepY, nX += stepX)
                {
                    if (nY < minYY || nY > maxYY) break; // Прерывание цикла, если пределы по Y достигнуты
                    if (nX < minXX || nX > maxXX) break; // Прерывание цикла, если пределы по X достигнуты

                    ClearPreviousCuts();  // Очистка предыдущих вырезов перед новой итерацией

                    // Расчет максимального размера треугольника для текущей итерации
                    double maxTriangleWidthX = xRange / nX;
                    double maxTriangleWidthY = yRange / nY;
                    double maxTriangleSide = Math.Min(maxTriangleWidthX, maxTriangleWidthY);
                    double calculatedA = maxTriangleSide * Math.Sqrt(3) / 2;  // Максимально допустимый размер стороны
                    double currentA = a;  // Текущий размер стороны

                    // Уменьшение размера треугольника, если он превышает допустимый
                    if (currentA > calculatedA)
                    {
                        currentA = calculatedA;
                        if (radioButtonManual.IsChecked == true)
                        {
                            MessageBox.Show($"Размер треугольника уменьшен до {currentA * 1000:F2} мм, чтобы уместить {nX}x{nY} треугольников в области.", "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }

                    double r = currentA / Math.Sqrt(3);  // Расчет радиуса описанной окружности

                    double r1X = xRange / nX;  // Шаг по оси X
                    double r1Y = yRange / nY;  // Шаг по оси Y
                    double x0 = x1 + r1X * (0.5 / nX);  // Начальная координата X с учетом центрирования
                    double y0 = y1 + r1Y * (0.5 / nY);  // Начальная координата Y с учетом центрирования
                    double x01 = x0;  // Сохранение начальной X для следующей строки

                    // Цикл по строкам матрицы
                    for (int i = 0; i < nY; i++)
                    {
                        bool type = true;
                        if (i % 2 == 1) type = false;  // Чередование типов треугольников для шахматного узора
                        // Цикл по столбцам матрицы
                        for (int j = 0; j < nX; j++)
                        {
                            Thread.Sleep(100);  // Задержка для визуализации процесса
                            if (type)
                            {
                                type = false;
                                triangle_1(currentA, r, x0, y0, z1, z);  // Создание треугольника типа 1
                                Thread.Sleep(20);
                                x0 += r1X;  // Сдвиг по X для следующего треугольника
                            }
                            else
                            {
                                triangle_2(currentA, r, x0, y0, z1, z);  // Создание треугольника типа 2
                                Thread.Sleep(20);
                                type = true;
                                x0 += r1X;
                            }
                        }
                        y0 += r1Y;  // Сдвиг по Y для следующей строки
                        x0 = x01;  // Сброс X для начала новой строки
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Неизвестная ошибка: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Обработчик события для расчета размеров области и вывода координат точек
        private void CalculateDimensions_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // Проверка корректности ввода координат (X1, X2, Y1, Y2, Z1, Z2)
                if (!TryParseDouble(textBoxX1.Text, out double x1) || !TryParseDouble(textBoxX2.Text, out double x2) ||
                    !TryParseDouble(textBoxY1.Text, out double y1) || !TryParseDouble(textBoxY2.Text, out double y2) ||
                    !TryParseDouble(textBoxZ1.Text, out double z1) || !TryParseDouble(textBoxZ2.Text, out double z2))
                {
                    MessageBox.Show("Ошибка: некорректный ввод для координат (X1, X2, Y1, Y2, Z1, Z2). Используйте числа с точкой или запятой.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                double width = Math.Abs(x2 - x1) * 1000;  // Вычисление ширины в мм
                double height = Math.Abs(y2 - y1) * 1000; // Вычисление высоты в мм
                double depth = Math.Abs(z2 - z1) * 1000;  // Вычисление глубины в мм

                string[] points = {
                    $"({x1:F3}, {y1:F3}, {z1:F3})",
                    $"({x1:F3}, {y1:F3}, {z2:F3})",
                    $"({x1:F3}, {y2:F3}, {z1:F3})",
                    $"({x1:F3}, {y2:F3}, {z2:F3})",
                    $"({x2:F3}, {y1:F3}, {z1:F3})",
                    $"({x2:F3}, {y1:F3}, {z2:F3})",
                    $"({x2:F3}, {y2:F3}, {z1:F3})",
                    $"({x2:F3}, {y2:F3}, {z2:F3})"
                };

                textBlockInfo.Text = "Информация о выбранном поле:\n\n"; // Установка текста информации
                textBlockInfo.Text += $"Размеры:\nШирина: {width:F3} мм\nВысота: {height:F3} мм\nГлубина: {depth:F3} мм\n\n";
                textBlockPoints.Text = "Координаты 8 точек:\n"; // Установка текста координат
                foreach (string point in points)
                {
                    textBlockPoints.Text += point + "\n";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Неизвестная ошибка: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Метод для парсинга строки в целое число с учетом культуры
        private bool TryParseInt(string value, out int result)
        {
            return int.TryParse(value.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out result);
        }

        // Метод для парсинга строки в число с плавающей точкой с учетом культуры
        private bool TryParseDouble(string value, out double result)
        {
            return double.TryParse(value.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out result);
        }

        // Метод для создания треугольника типа 1 в 3D-эскизе
        private void triangle_1(double a, double r, double x, double y, double z, double z1)
        {
            z += z1;
            swModel = (ModelDoc2)swApp.ActiveDoc;
            if (swModel == null)
            {
                MessageBox.Show("Ошибка: модель не найдена!", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            swSketchManager = swModel.SketchManager;
            swModel.ShowNamedView2("*Сзади", (int)swStandardViews_e.swIsometricView); // Установка изометрического вида сзади
            swSketchManager.Insert3DSketch(true); // Включение 3D-эскиза

            double h = Math.Sqrt(3) / 2 * a; // Вычисление высоты треугольника
            double x1 = x - a / 2, y1 = y - h / 3; // Координаты первой вершины
            double x2 = x + a / 2, y2 = y - h / 3; // Координаты второй вершины
            double x3 = x, y3 = y + 2 * h / 3;     // Координаты третьей вершины

            swSketchManager.CreateLine(x1, y1, z, x2, y2, z); // Создание первой линии
            swSketchManager.CreateLine(x2, y2, z, x3, y3, z); // Создание второй линии
            swSketchManager.CreateLine(x3, y3, z, x1, y1, z); // Создание третьей линии

            swModel.ClearSelection2(true); // Очистка текущей селекции
            swSketchManager.Insert3DSketch(true); // Завершение 3D-эскиза

            FeatureManager featureManager = swModel.FeatureManager;
            Feature cutFeature = (Feature)featureManager.FeatureCut3(
                true, false, false, (int)swEndConditions_e.swEndCondBlind, (int)swEndConditions_e.swEndCondBlind,
                Math.Abs(z1 * 2), Math.Abs(z1 * 2), false, false, false, false, 0.0, 0.0, false, false, false,
                false, false, false, false, false, false, false, 0, 0.0, false); // Создание выреза

            if (cutFeature != null)
            {
                cutFeature.Name = "StepCut_" + ++stepCount; // Установка имени выреза
            }
        }

        // Метод для создания треугольника типа 2 в 3D-эскизе
        private void triangle_2(double a, double r, double x, double y, double z, double z1)
        {
            z += z1;
            swModel = (ModelDoc2)swApp.ActiveDoc;
            if (swModel == null)
            {
                MessageBox.Show("Ошибка: модель не найдена!", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            swSketchManager = swModel.SketchManager;
            swModel.ShowNamedView2("*Сзади", (int)swStandardViews_e.swIsometricView); // Установка изометрического вида сзади
            swSketchManager.Insert3DSketch(true); // Включение 3D-эскиза

            double h = Math.Sqrt(3) / 2 * a; // Вычисление высоты треугольника
            double x1 = x - a / 2, y1 = y + 2 * h / 3; // Координаты первой вершины
            double x2 = x + a / 2, y2 = y + 2 * h / 3; // Координаты второй вершины
            double x3 = x, y3 = y - h / 3;             // Координаты третьей вершины

            swSketchManager.CreateLine(x1, y1, z, x2, y2, z); // Создание первой линии
            swSketchManager.CreateLine(x2, y2, z, x3, y3, z); // Создание второй линии
            swSketchManager.CreateLine(x3, y3, z, x1, y1, z); // Создание третьей линии

            swModel.ClearSelection2(true); // Очистка текущей селекции
            swSketchManager.Insert3DSketch(true); // Завершение 3D-эскиза

            FeatureManager featureManager = swModel.FeatureManager;
            Feature cutFeature = (Feature)featureManager.FeatureCut3(
                true, false, false, (int)swEndConditions_e.swEndCondBlind, (int)swEndConditions_e.swEndCondBlind,
                Math.Abs(z1 * 2), Math.Abs(z1 * 2), false, false, false, false, 0.0, 0.0, false, false, false,
                false, false, false, false, false, false, false, 0, 0.0, false); // Создание выреза

            if (cutFeature != null)
            {
                cutFeature.Name = "StepCut_" + ++stepCount; // Установка имени выреза
            }
        }

        // Метод для удаления предыдущих вырезов из модели
        private void ClearPreviousCuts()
        {
            List<Feature> featuresToDelete = new List<Feature>();
            Feature feature = (Feature)swModel.FirstFeature();

            while (feature != null)
            {
                string featureName = feature.GetTypeName2();
                string featureCustomName = feature.Name;

                if ((featureName.Contains("ICE") || featureName.Contains("Вырез")) && featureCustomName.StartsWith("StepCut_"))
                {
                    featuresToDelete.Add(feature);
                }

                feature = (Feature)feature.GetNextFeature();
            }

            foreach (Feature f in featuresToDelete)
            {
                f.Select2(false, -1);
                swModel.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed); // Удаление выбранных объектов
            }
        }

        // Обработчик события для очистки предыдущих вырезов
        private void ClearPrevious_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ClearPreviousCuts();
                MessageBox.Show("Предыдущие вырезы успешно удалены.", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при очистке: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Обработчик события для полной очистки модели и создания новой детали
        private void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<Feature> featuresToDelete = new List<Feature>();
                Feature feature = (Feature)swModel.FirstFeature();

                while (feature != null)
                {
                    string featureName = feature.GetTypeName2();
                    if (featureName.Contains("ICE") || featureName.Contains("Вырез") || featureName.Contains("Sketch") ||
                        featureName.Contains("Boss-Extrude") || featureName.Contains("Extrude"))
                    {
                        featuresToDelete.Add(feature);
                    }
                    feature = (Feature)feature.GetNextFeature();
                }

                foreach (Feature f in featuresToDelete)
                {
                    f.Select2(false, -1);
                    swModel.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed); // Удаление выбранных объектов
                }

                swModel.ClearSelection2(true); // Очистка текущей селекции

                swApp.CloseDoc(swModel.GetTitle()); // Закрытие текущего документа
                swApp.NewPart(); // Создание новой детали
                swModel = (ModelDoc2)swApp.IActiveDoc2;
                swSketchManager = (SketchManager)swModel.SketchManager;

                if (swModel == null || swSketchManager == null)
                {
                    throw new Exception("Не удалось создать новую деталь после очистки.");
                }

                stepCount = 0; // Сброс счетчика вырезов
                MessageBox.Show("Все элементы успешно удалены, создана новая деталь.", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при очистке: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}