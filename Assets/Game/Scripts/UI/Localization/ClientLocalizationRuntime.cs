using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RAV.Scripts.UI.Localization
{
    public enum ClientLanguage
    {
        English = 0,
        Ukrainian = 1,
        Russian = 2,
    }

    public static class ClientLanguageUtility
    {
        public static ClientLanguage Parse(string value)
        {
            if (string.Equals(value, "Ukrainian", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "uk", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "ua", StringComparison.OrdinalIgnoreCase))
            {
                return ClientLanguage.Ukrainian;
            }

            if (string.Equals(value, "Russian", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "ru", StringComparison.OrdinalIgnoreCase))
            {
                return ClientLanguage.Russian;
            }

            return ClientLanguage.English;
        }

        public static ClientLanguage FromDropdownIndex(int index)
        {
            return index == (int)ClientLanguage.Ukrainian
                ? ClientLanguage.Ukrainian
                : index == (int)ClientLanguage.Russian
                    ? ClientLanguage.Russian
                    : ClientLanguage.English;
        }

        public static string ToPreferenceValue(ClientLanguage language)
        {
            return language == ClientLanguage.Ukrainian
                ? "Ukrainian"
                : language == ClientLanguage.Russian
                    ? "Russian"
                    : "English";
        }

        public static int ToDropdownIndex(string value)
        {
            return (int)Parse(value);
        }

        public static string[] GetDropdownLabels()
        {
            return new[] { "English", "Українська", "Русский" };
        }
    }

    public static class ClientLanguageService
    {
        public const string PreferenceKey = "Settings.Language";

        private static ClientLanguage _currentLanguage = ClientLanguage.English;
        private static bool _initialized;

        public static event Action<ClientLanguage> LanguageChanged;

        public static ClientLanguage Current
        {
            get
            {
                EnsureInitialized();
                return _currentLanguage;
            }
        }

        public static void Initialize()
        {
            _currentLanguage = ClientLanguageUtility.Parse(
                PlayerPrefs.GetString(PreferenceKey, ClientLanguageUtility.ToPreferenceValue(ClientLanguage.English)));
            _initialized = true;
        }

        public static void SetLanguage(ClientLanguage language, bool persist = true)
        {
            EnsureInitialized();
            _currentLanguage = ClientLanguageUtility.FromDropdownIndex((int)language);

            if (persist)
            {
                PlayerPrefs.SetString(PreferenceKey, ClientLanguageUtility.ToPreferenceValue(_currentLanguage));
                PlayerPrefs.Save();
            }

            ClientLocalizationRuntime.RefreshAll();
            LanguageChanged?.Invoke(_currentLanguage);
        }

        private static void EnsureInitialized()
        {
            if (!_initialized)
            {
                Initialize();
            }
        }
    }

    public static class ClientLocalizationCatalog
    {
        private static readonly Dictionary<string, string> CanonicalSources =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "NoPenetration", "No penetration" },
                { "АВТОУПРАВЛІННЯ", "Autonomous Control" },
            };

        private static readonly Dictionary<string, string[]> ExactTranslations =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "Battle server", new[] { "Ігровий сервер", "Игровой сервер" } },
                { "Online", new[] { "Онлайн", "Онлайн" } },
                { "Ping", new[] { "Пінг", "Пинг" } },
                { "ms", new[] { "мс", "мс" } },
                { "Checking servers...", new[] { "Перевірка серверів...", "Проверка серверов..." } },
                { "Server list unavailable", new[] { "Список серверів недоступний", "Список серверов недоступен" } },
                { "No servers online", new[] { "Немає активних серверів", "Нет активных серверов" } },
                { "Choose another server", new[] { "Виберіть інший сервер", "Выберите другой сервер" } },
                { "Server crosshair", new[] { "Приціл сервера", "Прицел сервера" } },
                { "Hull Armor", new[] { "Броня корпусу", "Броня корпуса" } },
                { "Turret Traverse Speed", new[] { "Поворот башти", "Поворот башни" } },
                { "SURVIVABILITY", new[] { "ЖИВУЧІСТЬ", "ЖИВУЧЕСТЬ" } },
                { "FIREPOWER", new[] { "ВОГНЕВА МОГУТНІСТЬ", "ОГНЕВАЯ МОЩЬ" } },
                { "DAMAGE", new[] { "ШКОДА", "УРОН" } },
                { "To hangar", new[] { "В ангар", "В ангар" } },
                { "Leaving the battle locks this robot until the match ends.", new[] { "Якщо вийти в ангар, робот буде недоступний до кінця бою.", "При выходе в ангар робот будет недоступен до конца боя." } },
                { "High latency (over 150 ms). Check your internet connection.", new[] { "Затримка понад 150 мс. Перевірте з’єднання з інтернетом.", "Задержка больше 150 мс. Проверьте подключение к интернету." } },
                { "ADAMANT", new[] { "АДАМАНТ", "АДАМАНТ" } },
                { "IN BATTLE", new[] { "У БОЮ", "В БОЮ" } },
                { "Robot is still in battle.", new[] { "Робот ще в бою. Виберіть іншого робота або дочекайтеся завершення бою.", "Робот ещё в бою. Выберите другого робота или дождитесь окончания боя." } },
                { "Low", new[] { "Низька", "Низкое" } },
                { "Medium", new[] { "Середня", "Среднее" } },
                { "High", new[] { "Висока", "Высокое" } },
                { "Very High", new[] { "Дуже висока", "Очень высокое" } },
                { "Current resolution", new[] { "Поточна роздільна здатність", "Текущее разрешение" } },
                { "Penetrated", new[] { "Пробито", "Пробитие" } },
                { "No penetration", new[] { "Не пробито", "Не пробито" } },
                { "Miss", new[] { "Промах", "Промах" } },
                { "km/h", new[] { "км/год", "км/ч" } },
                { "FREE XP", new[] { "ВІЛЬНИЙ XP", "СВОБ. XP" } },
                { "win rate", new[] { "перемоги, %", "победы, %" } },
                { "PROFILE // LOADING...", new[] { "ПРОФІЛЬ // ЗАВАНТАЖЕННЯ...", "ПРОФИЛЬ // ЗАГРУЗКА..." } },
                { "PROFILE // OFFLINE", new[] { "ПРОФІЛЬ // ПОЗА МЕРЕЖЕЮ", "ПРОФИЛЬ // ВНЕ СЕТИ" } },
                { "PROFILE // ERROR", new[] { "ПРОФІЛЬ // ПОМИЛКА", "ПРОФИЛЬ // ОШИБКА" } },
                { "RECORD (LOADING)", new[] { "СТАТИСТИКА ЗАВАНТАЖУЄТЬСЯ", "ЗАГРУЗКА СТАТИСТИКИ" } },
                { "LOADING PLAYER DATA", new[] { "ЗАВАНТАЖЕННЯ ДАНИХ ГРАВЦЯ", "ЗАГРУЗКА ДАННЫХ ИГРОКА" } },
                { "NO SERVER HISTORY", new[] { "НЕМАЄ ДАНИХ СЕРВЕРА", "НЕТ ДАННЫХ СЕРВЕРА" } },
                { "STATISTICS UNAVAILABLE", new[] { "СТАТИСТИКА НЕДОСТУПНА", "СТАТИСТИКА НЕДОСТУПНА" } },
                { "Unable to load server statistics.", new[] { "Не вдалося завантажити статистику.", "Не удалось загрузить статистику." } },
                { "SELECT A ROBOT", new[] { "ВИБЕРІТЬ РОБОТА", "ВЫБЕРИТЕ РОБОТА" } },
                { "NO BATTLE HISTORY", new[] { "БОЇВ ЩЕ НЕ БУЛО", "БОЁВ ПОКА НЕ БЫЛО" } },
                { "In hangar", new[] { "В ангарі", "В ангаре" } },
                { "Researched", new[] { "Досліджено", "Исследовано" } },
                { "Ready to research", new[] { "Можна дослідити", "Можно исследовать" } },
                { "Not researched", new[] { "Не досліджено", "Не исследовано" } },
                { "In combat", new[] { "У бою", "В бою" } },
                { "Buy {0} for {1} bolts?", new[] { "Купити {0} за {1} болтів?", "Купить {0} за {1} болтов?" } },
                { "Research {0}?\n{1}: -{2} XP", new[] { "Дослідити {0}?\n{1}: -{2} XP", "Исследовать {0}?\n{1}: -{2} XP" } },
                { "previous vehicle", new[] { "попередню машину", "предыдущую машину" } },
                { "In collection", new[] { "Придбано", "Куплено" } },
                { "from {0}", new[] { "від {0}", "от {0}" } },
                { "First acquire {0}", new[] { "Спершу придбайте {0}", "Сначала купите {0}" } },
                { "Need {0} XP on {1}", new[] { "Бракує {0} XP на {1}", "Не хватает {0} XP на {1}" } },
                { "Spend {0} XP from {1}", new[] { "Витратити {0} XP з {1}", "Потратить {0} XP с {1}" } },
                { "Short by {0} bolts", new[] { "Бракує болтів: {0}", "Не хватает болтов: {0}" } },
                { "Purchased and in your hangar", new[] { "Придбано й додано до ангара", "Куплено и добавлено в ангар" } },
                { "Purchased. Available after battle", new[] { "Придбано. Доступно після бою", "Куплено. Доступно после боя" } },
                { "Not in hangar", new[] { "Немає в ангарі", "Нет в ангаре" } },
                { "Price unavailable", new[] { "Ціна недоступна", "Цена недоступна" } },
                { "Research cost", new[] { "Вартість дослідження", "Стоимость исследования" } },
                { "Purchase cost", new[] { "Вартість у болтах", "Стоимость в болтах" } },
                { "Owned", new[] { "У наявності", "В наличии" } },
                { "Unavailable", new[] { "Недоступно", "Недоступно" } },
                { "--% WINS", new[] { "--% ПЕРЕМОГ", "--% ПОБЕД" } },
                { "--% LOSSES", new[] { "--% ПОРАЗОК", "--% ПОРАЖЕНИЙ" } },
                { "BATTLE", new[] { "БІЙ", "БОЙ" } },
                { "MOBILITY", new[] { "МОБІЛЬНІСТЬ", "МОБИЛЬНОСТЬ" } },
                { "Reload Status ", new[] { "Статус перезаряджання ", "Статус перезарядки " } },
                { "Available Free XP: 0", new[] { "Доступний вільний досвід: 0", "Доступный свободный опыт: 0" } },
                { "average damage", new[] { "середня шкода", "средний урон" } },
                { "Average DPS", new[] { "Середній DPS", "Средний DPS" } },
                { "View Range", new[] { "Дальність огляду", "Дальность обзора" } },
                { "Research", new[] { "Досліджувати", "Исследовать" } },
                { "Disconnect", new[] { "Від'єднатися", "Отключиться" } },
                { "kills", new[] { "знищень", "убийств" } },
                { "WIN RATE", new[] { "ПЕРЕМОГИ, %", "ПОБЕДЫ, %" } },
                { "LOSSES", new[] { "ПОРАЗКИ", "ПОРАЖЕНИЯ" } },
                { "WINS", new[] { "ПЕРЕМОГИ", "ПОБЕДЫ" } },
                { "battles", new[] { "боїв", "боёв" } },
                { "BATTLES", new[] { "БОЇ", "БОИ" } },
                { "Camera shake", new[] { "Тремтіння камери", "Тряска камеры" } },
                { "Damage", new[] { "Шкода", "Урон" } },
                { "FRONT / SIDE / REAR", new[] { "ПЕРЕД / БІК / ЗАД", "ПЕРЕД / БОК / ЗАД" } },
                { "XP", new[] { "ДОСВІД", "ОПЫТ" } },
                { "XP amount", new[] { "Кількість досвіду", "Количество опыта" } },
                { "Aim Time", new[] { "Час прицілювання", "Время прицеливания" } },
                { "Top Speed", new[] { "Макс. швидкість", "Макс. скорость" } },
                { "Buy", new[] { "Купити", "Купить" } },
                { "Error", new[] { "Помилка", "Ошибка" } },
                { "Save Login Info", new[] { "Запам’ятати мене", "Запомнить меня" } },
                { "Resume", new[] { "Продовжити", "Продолжить" } },
                { "Reload Time", new[] { "Перезаряджання", "Перезарядка" } },
                { "PROFILE", new[] { "ПРОФІЛЬ", "ПРОФИЛЬ" } },
                { "INACTIVE", new[] { "НЕАКТИВНИЙ", "НЕАКТИВЕН" } },
                { "Confirm", new[] { "Підтвердити", "Подтвердить" } },
                { "BOLTS", new[] { "БОЛТИ", "БОЛТЫ" } },
                { "MMR", new[] { "MMR", "MMR" } },
                { "MMR RATING", new[] { "РЕЙТИНГ MMR", "РЕЙТИНГ MMR" } },
                { "Projectile Speed", new[] { "Швидкість снаряда", "Скорость снаряда" } },
                { "Accuracy", new[] { "Точність", "Точность" } },
                { "Penetration", new[] { "Пробиття", "Пробитие" } },
                { "Is Penetration", new[] { "Пробиття", "Пробитие" } },
                { "Ammo Capacity", new[] { "Боєзапас", "Боекомплект" } },
                { "Engine Power", new[] { "Потужність двигуна", "Мощность двигателя" } },
                { "Hull Traverse Speed", new[] { "Поворот корпусу", "Поворот корпуса" } },
                { "Turret Armor", new[] { "Броня башти", "Броня башни" } },
                { "Acceleration", new[] { "Прискорення", "Ускорение" } },
                { "Hit Points", new[] { "Очки міцності", "Очки прочности" } },
                { "Reticle Opacity", new[] { "Непрозорість прицілу", "Непрозрачность прицела" } },
                { "Dropdown scroll sensitivity", new[] { "Прокручування списків", "Прокрутка списков" } },
                { "Mouse sensitivity", new[] { "Чутливість миші", "Чувствительность мыши" } },
                { "Sniper sensitivity", new[] { "Чутливість в оптиці", "Чувствительность в оптике" } },
                { "Vertical sync", new[] { "Вертикальна синхронізація", "Вертикальная синхронизация" } },
                { "FPS limit", new[] { "Ліміт FPS", "Лимит FPS" } },
                { "Resolution", new[] { "Роздільна здатність", "Разрешение" } },
                { "Graphics quality", new[] { "Якість графіки", "Качество графики" } },
                { "Gamma", new[] { "Гамма", "Гамма" } },
                { "General", new[] { "Загальні", "Общие" } },
                { "Video", new[] { "Відео", "Видео" } },
                { "Sound", new[] { "Звук", "Звук" } },
                { "Controls", new[] { "Керування", "Управление" } },
                { "Apply", new[] { "Застосувати", "Применить" } },
                { "Back", new[] { "Назад", "Назад" } },
                { "Language", new[] { "Мова", "Язык" } },
                { "Settings", new[] { "Налаштування", "Настройки" } },
                { "LOGIN", new[] { "ВХІД", "ВХОД" } },
                { "REGISTER", new[] { "РЕЄСТРАЦІЯ", "РЕГИСТРАЦИЯ" } },
                { "Enter login", new[] { "Введіть логін", "Введите логин" } },
                { "Enter password", new[] { "Введіть пароль", "Введите пароль" } },
                { "TECH TREE", new[] { "ДЕРЕВО ТЕХНОЛОГІЙ", "ДЕРЕВО ТЕХНОЛОГИЙ" } },
                { "CONVERT", new[] { "КОНВЕРТУВАТИ", "КОНВЕРТИРОВАТЬ" } },
                { "CONVERT FREE XP", new[] { "КОНВЕРТУВАТИ ВІЛЬНИЙ ДОСВІД", "КОНВЕРТИРОВАТЬ СВОБОДНЫЙ ОПЫТ" } },
                { "Option A", new[] { "Варіант A", "Вариант A" } },
                { "Cancel", new[] { "Скасувати", "Отмена" } },
                { "CLOSE", new[] { "ЗАКРИТИ", "ЗАКРЫТЬ" } },
                { "OK", new[] { "OK", "OK" } },
                { "Loading...", new[] { "Завантаження...", "Загрузка..." } },
                { "Loading", new[] { "Завантаження", "Загрузка" } },
                { "Connecting to battle server", new[] { "Підключення до бойового сервера", "Подключение к боевому серверу" } },
                { "Connected", new[] { "Підключено", "Подключено" } },
                { "Server offline. Reconnecting", new[] { "Сервер недоступний. Повторне підключення", "Сервер недоступен. Повторное подключение" } },
                { "Autonomous Control", new[] { "Автономне керування", "Автономное управление" } },
                { "Searching for players, please wait!", new[] { "Пошук гравців, зачекайте!", "Поиск игроков, подождите!" } },
                { "Your ping is too high (>150 ms).\nFor a smooth gameplay experience, please\nclose downloads and background applications.", new[] { "Ваш пінг надто високий (>150 мс).\nДля плавної гри закрийте завантаження\nта фонові застосунки.", "Ваш пинг слишком высокий (>150 мс).\nДля плавной игры закройте загрузки\nи фоновые приложения." } },
                { "Your ping is too high (>150 ms).\nFor a smooth gameplay experience, please\ncheck your internet connection. \nYou cannot join the game with this level of\nlatency.", new[] { "Ваш пінг надто високий (>150 мс).\nДля комфортної гри перевірте підключення до інтернету.\nВи не можете приєднатися до гри з такою\nзатримкою.", "Ваш пинг слишком высокий (>150 мс).\nДля комфортной игры проверьте подключение к интернету.\nВы не можете присоединиться к игре с такой\nзадержкой." } },
                { "Do you want to return to the \nmain menu?", new[] { "Повернутися до\nголовного меню?", "Вернуться в\nглавное меню?" } },
                { "PENETRATION STATUS", new[] { "СТАТУС ПРОБИТТЯ", "СТАТУС ПРОБИТИЯ" } },
                { "aim status", new[] { "статус прицілювання", "статус прицеливания" } },
                { "Music", new[] { "Музика", "Музыка" } },
                { "Commander voice", new[] { "Голос командира", "Голос командира" } },
                { "Sound effects", new[] { "Звукові ефекти", "Звуковые эффекты" } },
                { "Interface", new[] { "Інтерфейс", "Интерфейс" } },
                { "Vehicle", new[] { "Машина", "Машина" } },
                { "Player", new[] { "Гравець", "Игрок" } },
                { "Robot name", new[] { "Назва машини", "Название машины" } },
                { "VEHICLE STATISTICS", new[] { "СТАТИСТИКА МАШИНИ", "СТАТИСТИКА МАШИНЫ" } },
                { "ROBOTS PLAYED", new[] { "МОЇ МАШИНИ", "МОИ МАШИНЫ" } },
                { "Turn Acceleration", new[] { "Прискорення повороту", "Ускорение поворота" } },
                { "Display mode", new[] { "Режим екрана", "Режим экрана" } },
                { "TYPE", new[] { "ТИП", "ТИП" } },
                { "Nickname", new[] { "Нікнейм", "Никнейм" } },
                { "bolts", new[] { "болти", "болты" } },
                { "name", new[] { "назва", "название" } },
                { "exp", new[] { "досвід", "опыт" } },
                { "lvl", new[] { "рів.", "ур." } },
                { "Success!", new[] { "Успішно!", "Успешно!" } },
                { "EMPTY", new[] { "ПУСТО", "ПУСТО" } },
                { "READY", new[] { "ГОТОВО", "ГОТОВ" } },
                { "AIM READY", new[] { "ПРИЦІЛ ГОТОВИЙ", "ПРИЦЕЛ ГОТОВ" } },
                { "DISABLE AUTOPILOT", new[] { "ВИМКНУТИ АВТОПІЛОТ", "ОТКЛЮЧИТЬ АВТОПИЛОТ" } },
                { "ENABLE AUTOPILOT", new[] { "УВІМКНУТИ АВТОПІЛОТ", "ВКЛЮЧИТЬ АВТОПИЛОТ" } },
                { "FullScreen", new[] { "Повний екран", "Полный экран" } },
                { "Windowed", new[] { "Віконний режим", "Оконный режим" } },
                { "Trying to connect to battle server", new[] { "Спроба підключення до бойового сервера", "Попытка подключения к боевому серверу" } },
                { "Preparing multiplayer connection", new[] { "Підготовка підключення до мережевої гри", "Подготовка подключения к сетевой игре" } },
                { "API: requesting multiplayer server address", new[] { "API: запит адреси сервера мережевої гри", "API: запрос адреса сервера сетевой игры" } },
                { "Dedicated server: connecting", new[] { "Виділений сервер: підключення", "Выделенный сервер: подключение" } },
                { "Dedicated server: connected", new[] { "Виділений сервер: підключено", "Выделенный сервер: подключено" } },
                { "Connection failed. Retrying", new[] { "Не вдалося підключитися. Повторна спроба", "Не удалось подключиться. Повторная попытка" } },
                { "Connection failed. Battle server is not responding", new[] { "Не вдалося підключитися. Бойовий сервер не відповідає", "Не удалось подключиться. Боевой сервер не отвечает" } },
                { "Connection stopped", new[] { "Підключення зупинено", "Подключение остановлено" } },
                { "Login required before multiplayer connection", new[] { "Для підключення до мережевої гри потрібно увійти", "Для подключения к сетевой игре необходимо войти" } },
                { "Log in before connecting to the battle server.", new[] { "Увійдіть перед підключенням до бойового сервера.", "Войдите перед подключением к боевому серверу." } },
                { "Free XP conversion is disabled in offline menu test mode.", new[] { "Конвертацію вільного досвіду вимкнено в автономному тестовому режимі меню.", "Конвертация свободного опыта отключена в автономном тестовом режиме меню." } },
                { "Profile service is not available.", new[] { "Сервіс профілю недоступний.", "Сервис профиля недоступен." } },
                { "Choose vehicle", new[] { "Оберіть машину", "Выберите машину" } },
                { "Choose a vehicle and XP amount.", new[] { "Оберіть машину та кількість досвіду.", "Выберите машину и количество опыта." } },
                { "Unable to convert Free XP.", new[] { "Не вдалося конвертувати вільний досвід.", "Не удалось конвертировать свободный опыт." } },
                { "Free XP conversion timed out.", new[] { "Час очікування конвертації вільного досвіду вичерпано.", "Время ожидания конвертации свободного опыта истекло." } },
                { "Unable to switch robot.", new[] { "Не вдалося змінити машину.", "Не удалось сменить машину." } },
                { "Unable to sell robot.", new[] { "Не вдалося продати машину.", "Не удалось продать машину." } },
                { "Vehicle data is not loaded.", new[] { "Дані машини не завантажено.", "Данные машины не загружены." } },
                { "Vehicle selling is unavailable in offline menu test mode.", new[] { "Продаж машин недоступний в автономному тестовому режимі меню.", "Продажа машин недоступна в автономном тестовом режиме меню." } },
                { "Robot sale timed out.", new[] { "Час очікування продажу машини вичерпано.", "Время ожидания продажи машины истекло." } },
                { "Robot switch timed out.", new[] { "Час очікування зміни машини вичерпано.", "Время ожидания смены машины истекло." } },
                { "No vehicle data received from server!", new[] { "Не отримано дані машин із сервера!", "Данные машин от сервера не получены!" } },
                { "Development tree UI is not configured.", new[] { "Інтерфейс дерева розвитку не налаштовано.", "Интерфейс дерева развития не настроен." } },
                { "No data to build UI!", new[] { "Немає даних для побудови інтерфейсу!", "Нет данных для построения интерфейса!" } },
                { "Required predecessor vehicle is not owned.", new[] { "Не придбано необхідну попередню машину.", "Не приобретена необходимая предыдущая машина." } },
                { "Unable to research robot.", new[] { "Не вдалося дослідити машину.", "Не удалось исследовать машину." } },
                { "Profile is not loaded.", new[] { "Профіль не завантажено.", "Профиль не загружен." } },
                { "Unable to buy robot.", new[] { "Не вдалося придбати машину.", "Не удалось купить машину." } },
                { "Robot operation timed out.", new[] { "Час очікування операції з машиною вичерпано.", "Время ожидания операции с машиной истекло." } },
                { "TEAM BATTLE", new[] { "КОМАНДНИЙ БІЙ", "КОМАНДНЫЙ БОЙ" } },
                { "UNKNOWN MAP", new[] { "НЕВІДОМА КАРТА", "НЕИЗВЕСТНАЯ КАРТА" } },
                { "VICTORY", new[] { "ПЕРЕМОГА", "ПОБЕДА" } },
                { "DEFEAT", new[] { "ПОРАЗКА", "ПОРАЖЕНИЕ" } },
                { "DRAW", new[] { "НІЧИЯ", "НИЧЬЯ" } },
                { "BATTLE COMPLETE", new[] { "БІЙ ЗАВЕРШЕНО", "БОЙ ЗАВЕРШЁН" } },
                { "TACTICAL SNAPSHOT", new[] { "ТАКТИЧНИЙ ЗВІТ", "ТАКТИЧЕСКИЙ ОТЧЁТ" } },
                { "MAP", new[] { "КАРТА", "КАРТА" } },
                { "MODE", new[] { "РЕЖИМ", "РЕЖИМ" } },
                { "DURATION", new[] { "ТРИВАЛІСТЬ", "ДЛИТЕЛЬНОСТЬ" } },
                { "TEAM SCORE", new[] { "РАХУНОК КОМАНД", "СЧЁТ КОМАНД" } },
                { "MISSION DEBRIEF", new[] { "ПІДСУМКИ МІСІЇ", "РАЗБОР МИССИИ" } },
                { "BATTLE RESULT", new[] { "РЕЗУЛЬТАТ БОЮ", "РЕЗУЛЬТАТ БОЯ" } },
                { "REWARDS", new[] { "НАГОРОДИ", "НАГРАДЫ" } },
                { "COMBAT PERFORMANCE", new[] { "БОЙОВА ЕФЕКТИВНІСТЬ", "БОЕВАЯ ЭФФЕКТИВНОСТЬ" } },
                { "XP EARNED", new[] { "ЗАРОБЛЕНО ДОСВІДУ", "ЗАРАБОТАНО ОПЫТА" } },
                { "KILLS", new[] { "ЗНИЩЕНО", "УБИЙСТВА" } },
                { "REWARDS / SYNCHRONIZING", new[] { "НАГОРОДИ / СИНХРОНІЗАЦІЯ", "НАГРАДЫ / СИНХРОНИЗАЦИЯ" } },
                { "Close to refresh your profile", new[] { "Закрийте, щоб оновити профіль", "Закройте, чтобы обновить профиль" } },
                { "PENDING", new[] { "ОЧІКУЄТЬСЯ", "ОЖИДАЕТСЯ" } },
                { "some text", new[] { "текст", "текст" } },
            };

        static ClientLocalizationCatalog()
        {
            foreach (var pair in ExactTranslations)
            {
                foreach (string translated in pair.Value)
                {
                    // Preserve the first canonical spelling for shared translations.
                    CanonicalSources.TryAdd(translated, pair.Key);
                }
            }
        }

        public static string Translate(string source, ClientLanguage language)
        {
            if (string.IsNullOrEmpty(source))
            {
                return source;
            }

            if (TryGetSource(source, language, out string canonicalSource))
            {
                source = canonicalSource;
            }

            if (language == ClientLanguage.English)
            {
                return source;
            }

            if (ExactTranslations.TryGetValue(source, out string[] translations))
            {
                return translations[(int)language - 1];
            }

            return TranslateDynamic(source, language);
        }

        public static bool TryGetSource(string value, ClientLanguage language, out string source)
        {
            source = value;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            if (ExactTranslations.ContainsKey(value))
            {
                return true;
            }

            if (CanonicalSources.TryGetValue(value, out string canonical))
            {
                source = canonical;
                return true;
            }

            if (language == ClientLanguage.English || !ContainsCyrillic(value))
            {
                return true;
            }

            return TryGetDynamicSource(value, language, out source);
        }

        private static bool ContainsCyrillic(string value)
        {
            foreach (char character in value)
            {
                if (character >= '\u0400' && character <= '\u04FF')
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetDynamicSource(string value, ClientLanguage language, out string source)
        {
            source = value;
            int translationIndex = (int)language - 1;
            string[] availableFreeXpPrefixes = { "Доступний вільний досвід: ", "Доступный свободный опыт: " };
            string[] convertPrefixes = { "Конвертувати: ", "Конвертировать: " };
            string[] pingPrefixes = { "Пінг: ", "Пинг: " };
            string[] profilePrefixes = { "ПРОФІЛЬ // ", "ПРОФИЛЬ // " };
            string[] connectionAttemptPrefixes = { "Спроба підключення ", "Попытка подключения " };
            string[] apiAddressPrefixes = { "API: отримано адресу сервера ", "API: получен адрес сервера " };
            string[] serverConnectionPrefixes = { "Виділений сервер: підключення до ", "Выделенный сервер: подключение к " };
            string[] graphPrefixes = { "Не вдалося отримати дерево фракції: ", "Не удалось получить дерево фракции: " };

            if (value.StartsWith(availableFreeXpPrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "Available Free XP: " + value.Substring(availableFreeXpPrefixes[translationIndex].Length);
                return true;
            }

            if (value.StartsWith(convertPrefixes[translationIndex], StringComparison.Ordinal) && value.EndsWith(" XP", StringComparison.Ordinal))
            {
                source = "Convert: " + value.Substring(convertPrefixes[translationIndex].Length);
                return true;
            }

            if (value.StartsWith(pingPrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "Ping: " + value.Substring(pingPrefixes[translationIndex].Length);
                return true;
            }

            if (value.StartsWith(profilePrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "PROFILE // " + value.Substring(profilePrefixes[translationIndex].Length);
                return true;
            }

            if (value.StartsWith(connectionAttemptPrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "Connection attempt " + value.Substring(connectionAttemptPrefixes[translationIndex].Length);
                return true;
            }

            if (value.StartsWith(apiAddressPrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "API: server address received " + value.Substring(apiAddressPrefixes[translationIndex].Length);
                return true;
            }

            if (value.StartsWith(serverConnectionPrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "Dedicated server: connecting to " + value.Substring(serverConnectionPrefixes[translationIndex].Length);
                return true;
            }

            string insufficientBoltsPrefix = translationIndex == 0
                ? "Недостатньо болтів.\nціна: "
                : "Недостаточно болтов.\nцена: ";
            if (value.StartsWith(insufficientBoltsPrefix, StringComparison.Ordinal))
            {
                source = "Not enough bolts.\nprice: " + value.Substring(insufficientBoltsPrefix.Length);
                return true;
            }

            string sellPrefix = translationIndex == 0 ? "Продати " : "Продать ";
            string sellPriceMarker = translationIndex == 0 ? "?\nціна: " : "?\nцена: ";
            if (value.StartsWith(sellPrefix, StringComparison.Ordinal))
            {
                int sellPriceIndex = value.IndexOf(sellPriceMarker, sellPrefix.Length, StringComparison.Ordinal);
                if (sellPriceIndex >= 0)
                {
                    string vehicleName = value.Substring(sellPrefix.Length, sellPriceIndex - sellPrefix.Length);
                    source = "Sell " + vehicleName + "?\nprice: "
                        + value.Substring(sellPriceIndex + sellPriceMarker.Length);
                    return true;
                }
            }

            string researchPrefix = translationIndex == 0 ? "Дослідити машину?\n" : "Исследовать машину?\n";
            if (value.StartsWith(researchPrefix, StringComparison.Ordinal))
            {
                string researchValue = value.Substring(researchPrefix.Length);
                int researchSeparatorIndex = researchValue.IndexOf(": -", StringComparison.Ordinal);
                if (researchSeparatorIndex >= 0)
                {
                    source = "Research vehicle?\n" + researchValue;
                    return true;
                }
            }

            string buyPrefix = translationIndex == 0 ? "Придбати машину?\nціна: " : "Купить машину?\nцена: ";
            if (value.StartsWith(buyPrefix, StringComparison.Ordinal))
            {
                source = "Do you want buy?\nprice: " + value.Substring(buyPrefix.Length);
                return true;
            }

            if (value.StartsWith(graphPrefixes[translationIndex], StringComparison.Ordinal))
            {
                source = "Failed to get graph for faction: " + value.Substring(graphPrefixes[translationIndex].Length);
                return true;
            }

            string loadingPrefix = translationIndex == 0 ? "Завантаження" : "Загрузка";
            if (value.StartsWith(loadingPrefix, StringComparison.Ordinal))
            {
                string suffix = value.Substring(loadingPrefix.Length);
                bool onlyDots = suffix.Length > 0;
                for (int index = 0; index < suffix.Length; index++)
                {
                    onlyDots &= suffix[index] == '.';
                }

                if (onlyDots)
                {
                    source = "Loading" + suffix;
                    return true;
                }
            }

            string aimPrefix = translationIndex == 0 ? "ПРИЦІЛ " : "ПРИЦЕЛ ";
            if (value.StartsWith(aimPrefix, StringComparison.Ordinal))
            {
                source = "AIM " + value.Substring(aimPrefix.Length);
                return true;
            }

            string fpsPrefix = translationIndex == 0 ? "КАДРИ " : "КАДРЫ ";
            string pingLinePrefix = translationIndex == 0 ? "\nПІНГ " : "\nПИНГ ";
            if (value.StartsWith(fpsPrefix, StringComparison.Ordinal))
            {
                int pingIndex = value.IndexOf(pingLinePrefix, StringComparison.Ordinal);
                if (pingIndex >= 0 && value.EndsWith(" мс", StringComparison.Ordinal))
                {
                    string fps = value.Substring(fpsPrefix.Length, pingIndex - fpsPrefix.Length);
                    string ping = value.Substring(pingIndex + pingLinePrefix.Length, value.Length - pingIndex - pingLinePrefix.Length - 3);
                    source = "FPS " + fps + "\nPING " + ping + " ms";
                    return true;
                }
            }

            string drawSuffix = translationIndex == 0 ? " НІЧИЇХ" : " НИЧЬИХ";
            if (value.EndsWith(drawSuffix, StringComparison.Ordinal))
            {
                source = value.Substring(0, value.Length - drawSuffix.Length) + " DRAWS";
                return true;
            }

            string winSuffix = translationIndex == 0 ? " ПЕРЕМОГ" : " ПОБЕД";
            string lossSuffix = translationIndex == 0 ? " ПОРАЗОК" : " ПОРАЖЕНИЙ";
            if (value.EndsWith(winSuffix, StringComparison.Ordinal))
            {
                source = value.Substring(0, value.Length - winSuffix.Length) + " WINS";
                return true;
            }

            if (value.EndsWith(lossSuffix, StringComparison.Ordinal))
            {
                source = value.Substring(0, value.Length - lossSuffix.Length) + " LOSSES";
                return true;
            }

            string tierPrefix = translationIndex == 0 ? "РІВЕНЬ " : "УРОВЕНЬ ";
            if (value.StartsWith(tierPrefix, StringComparison.Ordinal))
            {
                source = "TIER " + value.Substring(tierPrefix.Length);
                return true;
            }

            return false;
        }

        private static string TranslateDynamic(string source, ClientLanguage language)
        {
            int translationIndex = (int)language - 1;
            if (source.StartsWith("Research: ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Дослідження: " : "Исследование: ") + source.Substring("Research: ".Length);
            }

            if (source.StartsWith("Purchase: ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Купівля: " : "Покупка: ") + source.Substring("Purchase: ".Length);
            }

            if (source.StartsWith("Available Free XP: ", StringComparison.Ordinal))
            {
                string value = source.Substring("Available Free XP: ".Length);
                string prefix = translationIndex == 0 ? "Доступний вільний досвід: " : "Доступный свободный опыт: ";
                return prefix + value;
            }

            if (source.StartsWith("Convert: ", StringComparison.Ordinal) && source.EndsWith(" XP", StringComparison.Ordinal))
            {
                string value = source.Substring("Convert: ".Length, source.Length - "Convert: ".Length - 3);
                string prefix = translationIndex == 0 ? "Конвертувати: " : "Конвертировать: ";
                return prefix + value + " XP";
            }

            if (source.StartsWith("Ping: ", StringComparison.Ordinal))
            {
                string value = source.Substring("Ping: ".Length);
                return (translationIndex == 0 ? "Пінг: " : "Пинг: ") + value;
            }

            if (source.StartsWith("PROFILE // ", StringComparison.Ordinal))
            {
                string value = source.Substring("PROFILE // ".Length);
                return (translationIndex == 0 ? "ПРОФІЛЬ // " : "ПРОФИЛЬ // ") + value;
            }

            if (source.StartsWith("RECORD (", StringComparison.Ordinal) && source.EndsWith(" BATTLES)", StringComparison.Ordinal))
            {
                string value = source.Substring("RECORD (".Length, source.Length - "RECORD (".Length - " BATTLES)".Length);
                return (translationIndex == 0 ? "ЗАПИС (" : "ЗАПИСЬ (") + value + (translationIndex == 0 ? " БОЇ)" : " БОЕВ)");
            }

            if (source.StartsWith("FPS ", StringComparison.Ordinal))
            {
                int pingIndex = source.IndexOf("\nPING ", StringComparison.Ordinal);
                if (pingIndex >= 0 && source.EndsWith(" ms", StringComparison.Ordinal))
                {
                    string fps = source.Substring(4, pingIndex - 4);
                    string ping = source.Substring(pingIndex + 6, source.Length - pingIndex - 9);
                    return (translationIndex == 0 ? "КАДРИ " : "КАДРЫ ") + fps
                        + (translationIndex == 0 ? "\nПІНГ " : "\nПИНГ ") + ping + (translationIndex == 0 ? " мс" : " мс");
                }
            }

            if (source.StartsWith("Loading", StringComparison.Ordinal))
            {
                string suffix = source.Substring("Loading".Length);
                bool onlyDots = suffix.Length > 0;
                for (int index = 0; index < suffix.Length; index++)
                {
                    onlyDots &= suffix[index] == '.';
                }

                if (onlyDots)
                {
                    return (translationIndex == 0 ? "Завантаження" : "Загрузка") + suffix;
                }
            }

            int separatorIndex = source.IndexOf(' ');
            if (separatorIndex > 0)
            {
                string value = source.Substring(0, separatorIndex);
                string suffix = source.Substring(separatorIndex);
                if (suffix == " DRAWS")
                {
                    return value + (translationIndex == 0 ? " НІЧИЇХ" : " НИЧЬИХ");
                }

                if (suffix == " WINS" || suffix == " LOSSES")
                {
                    string translatedSuffix = suffix == " WINS"
                        ? (translationIndex == 0 ? " ПЕРЕМОГ" : " ПОБЕД")
                        : (translationIndex == 0 ? " ПОРАЗОК" : " ПОРАЖЕНИЙ");
                    return value + translatedSuffix;
                }
            }

            if (source.StartsWith("TIER ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "РІВЕНЬ " : "УРОВЕНЬ ") + source.Substring("TIER ".Length);
            }

            if (source.StartsWith("AIM ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "ПРИЦІЛ " : "ПРИЦЕЛ ") + source.Substring("AIM ".Length);
            }

            if (source.StartsWith("Connection attempt ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Спроба підключення " : "Попытка подключения ")
                    + source.Substring("Connection attempt ".Length);
            }

            if (source.StartsWith("API: server address received ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "API: отримано адресу сервера " : "API: получен адрес сервера ")
                    + source.Substring("API: server address received ".Length);
            }

            if (source.StartsWith("Dedicated server: connecting to ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Виділений сервер: підключення до " : "Выделенный сервер: подключение к ")
                    + source.Substring("Dedicated server: connecting to ".Length);
            }

            if (source.StartsWith("Not enough bolts.\nprice: ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Недостатньо болтів.\nціна: " : "Недостаточно болтов.\nцена: ")
                    + source.Substring("Not enough bolts.\nprice: ".Length);
            }

            if (source.StartsWith("Sell ", StringComparison.Ordinal))
            {
                int priceIndex = source.IndexOf("?\nprice: ", StringComparison.Ordinal);
                if (priceIndex >= 5)
                {
                    string vehicleName = source.Substring(5, priceIndex - 5);
                    string price = source.Substring(priceIndex + "?\nprice: ".Length);
                    return (translationIndex == 0 ? "Продати " : "Продать ") + vehicleName
                        + (translationIndex == 0 ? "?\nціна: " : "?\nцена: ") + price;
                }
            }

            if (source.StartsWith("Research vehicle?\n", StringComparison.Ordinal))
            {
                string value = source.Substring("Research vehicle?\n".Length);
                int researchSeparatorIndex = value.IndexOf(": -", StringComparison.Ordinal);
                if (researchSeparatorIndex >= 0)
                {
                    string predecessor = value.Substring(0, researchSeparatorIndex);
                    string xp = value.Substring(researchSeparatorIndex + 3);
                    return (translationIndex == 0 ? "Дослідити машину?\n" : "Исследовать машину?\n")
                        + predecessor + ": -" + xp;
                }
            }

            if (source.StartsWith("Do you want buy?\nprice: ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Придбати машину?\nціна: " : "Купить машину?\nцена: ")
                    + source.Substring("Do you want buy?\nprice: ".Length);
            }

            if (source.StartsWith("Failed to get graph for faction: ", StringComparison.Ordinal))
            {
                return (translationIndex == 0 ? "Не вдалося отримати дерево фракції: " : "Не удалось получить дерево фракции: ")
                    + source.Substring("Failed to get graph for faction: ".Length);
            }

            return source;
        }
    }

    [DefaultExecutionOrder(-1000)]
    public sealed class ClientLocalizationRuntime : MonoBehaviour
    {
        private sealed class TrackedText
        {
            public string Source;
            public string Applied;
            public ClientLanguage Language;
        }

        private static ClientLocalizationRuntime _instance;

        private readonly Dictionary<TMP_Text, TrackedText> _tmpTexts = new Dictionary<TMP_Text, TrackedText>();
        private readonly Dictionary<Text, TrackedText> _legacyTexts = new Dictionary<Text, TrackedText>();
        private readonly HashSet<TMP_Dropdown> _languageDropdowns = new HashSet<TMP_Dropdown>();

        private float _nextScanTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallSceneHook()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;

            Scene activeScene = SceneManager.GetActiveScene();
            if (IsClientScene(activeScene))
            {
                EnsureInstance();
            }
        }

        public static void RefreshAll()
        {
            if (_instance == null)
            {
                return;
            }

            _instance.EnsureAuthLanguageDropdown();
            _instance.ScanAndApply();
        }

        public static void ConfigureLanguageDropdown(TMP_Dropdown dropdown)
        {
            if (_instance != null)
            {
                _instance.ConfigureDropdown(dropdown);
            }
        }

        public static string Translate(string source)
        {
            return ClientLocalizationCatalog.Translate(source, ClientLanguageService.Current);
        }

        public static string Translate(string source, ClientLanguage language)
        {
            return ClientLocalizationCatalog.Translate(source, language);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!IsClientScene(scene))
            {
                return;
            }

            EnsureInstance();
            _instance.EnsureAuthLanguageDropdown();
            _instance.ScanAndApply();
        }

        private static void EnsureInstance()
        {
            if (_instance != null)
            {
                return;
            }

            GameObject gameObject = new GameObject("Client Localization Runtime");
            _instance = gameObject.AddComponent<ClientLocalizationRuntime>();
            DontDestroyOnLoad(gameObject);
        }

        private static bool IsClientScene(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return false;
            }

            if (string.Equals(scene.name, "Client", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            GameObject[] roots = scene.GetRootGameObjects();
            for (int index = 0; index < roots.Length; index++)
            {
                if (roots[index].name == "ClientSettings")
                {
                    return true;
                }
            }

            return false;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            ClientLanguageService.Initialize();
            EnsureAuthLanguageDropdown();
            ScanAndApply();
        }

        private void Update()
        {
            if (Time.unscaledTime < _nextScanTime)
            {
                return;
            }

            _nextScanTime = Time.unscaledTime + 0.35f;
            EnsureAuthLanguageDropdown();
            ScanAndApply();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private readonly List<TMP_Text> _deadLabels = new List<TMP_Text>();
        private readonly List<Text> _deadLegacyLabels = new List<Text>();

        private static void RemoveDestroyed<T>(Dictionary<T, TrackedText> labels, List<T> removed) where T : Component
        {
            foreach (T label in labels.Keys)
            {
                if (label == null)
                {
                    removed.Add(label);
                }
            }
            foreach (T label in removed)
            {
                labels.Remove(label);
            }
            removed.Clear();
        }

        private void ScanAndApply()
        {
            ConfigureLanguageDropdowns();
            _literalValues.RemoveWhere(text => text == null);
            _languageDropdowns.RemoveWhere(dropdown => dropdown == null);
            RemoveDestroyed(_tmpTexts, _deadLabels);
            RemoveDestroyed(_legacyTexts, _deadLegacyLabels);

            TMP_Text[] tmpTexts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int index = 0; index < tmpTexts.Length; index++)
            {
                TMP_Text target = tmpTexts[index];
                if (!IsLoadedSceneObject(target))
                {
                    continue;
                }

                ApplyToText(target);
            }

            Text[] legacyTexts = Resources.FindObjectsOfTypeAll<Text>();
            for (int index = 0; index < legacyTexts.Length; index++)
            {
                Text target = legacyTexts[index];
                if (!IsLoadedSceneObject(target))
                {
                    continue;
                }

                ApplyToText(target);
            }
        }

        // User-entered data must never be interpreted as menu labels, even for names like "High".
        private readonly HashSet<TMP_Text> _literalValues = new HashSet<TMP_Text>();

        public static void PreserveValue(TMP_Text text)
        {
            if (_instance != null && text != null)
            {
                _instance._literalValues.Add(text);
            }
        }

        private void ApplyToText(TMP_Text target)
        {
            if (target == null)
            {
                return;
            }

            if (_literalValues.Contains(target))
            {
                return;
            }

            if (!_tmpTexts.TryGetValue(target, out TrackedText tracked))
            {
                var input = target.GetComponentInParent<TMP_InputField>(true);
                if (input != null && input.textComponent == target)
                {
                    return;
                }

                string currentText = target.text ?? string.Empty;
                ClientLocalizationCatalog.TryGetSource(
                    currentText,
                    ClientLanguageService.Current,
                    out string sourceText);
                tracked = new TrackedText { Source = sourceText, Applied = currentText };
                _tmpTexts.Add(target, tracked);
            }
            else if (string.Equals(target.text, tracked.Applied, StringComparison.Ordinal))
            {
                if (tracked.Language == ClientLanguageService.Current)
                {
                    return;
                }
            }
            else
            {
                string currentText = target.text ?? string.Empty;
                if (!ClientLocalizationCatalog.TryGetSource(
                        currentText,
                        ClientLanguageService.Current,
                        out string sourceText))
                {
                    sourceText = currentText;
                }

                tracked.Source = sourceText;
            }

            string translated = ClientLocalizationCatalog.Translate(tracked.Source, ClientLanguageService.Current);
            if (!string.Equals(target.text, translated, StringComparison.Ordinal))
            {
                target.text = translated;
            }

            tracked.Applied = translated;
            tracked.Language = ClientLanguageService.Current;
        }

        private void ApplyToText(Text target)
        {
            if (target == null)
            {
                return;
            }

            if (!_legacyTexts.TryGetValue(target, out TrackedText tracked))
            {
                var input = target.GetComponentInParent<InputField>(true);
                if (input != null && input.textComponent == target)
                {
                    return;
                }

                string currentText = target.text ?? string.Empty;
                ClientLocalizationCatalog.TryGetSource(
                    currentText,
                    ClientLanguageService.Current,
                    out string sourceText);
                tracked = new TrackedText { Source = sourceText, Applied = currentText };
                _legacyTexts.Add(target, tracked);
            }
            else if (string.Equals(target.text, tracked.Applied, StringComparison.Ordinal))
            {
                if (tracked.Language == ClientLanguageService.Current)
                {
                    return;
                }
            }
            else
            {
                string currentText = target.text ?? string.Empty;
                if (!ClientLocalizationCatalog.TryGetSource(
                        currentText,
                        ClientLanguageService.Current,
                        out string sourceText))
                {
                    sourceText = currentText;
                }

                tracked.Source = sourceText;
            }

            string translated = ClientLocalizationCatalog.Translate(tracked.Source, ClientLanguageService.Current);
            if (!string.Equals(target.text, translated, StringComparison.Ordinal))
            {
                target.text = translated;
            }

            tracked.Applied = translated;
            tracked.Language = ClientLanguageService.Current;
        }

        private void ConfigureLanguageDropdowns()
        {
            TMP_Dropdown[] dropdowns = Resources.FindObjectsOfTypeAll<TMP_Dropdown>();
            for (int index = 0; index < dropdowns.Length; index++)
            {
                TMP_Dropdown dropdown = dropdowns[index];
                if (IsLoadedSceneObject(dropdown) && IsLanguageDropdown(dropdown))
                {
                    ConfigureDropdown(dropdown);
                }
            }
        }

        private void ConfigureDropdown(TMP_Dropdown dropdown)
        {
            if (dropdown == null)
            {
                return;
            }

            bool first = _languageDropdowns.Add(dropdown);
            if (!first && dropdown.options.Count == 3)
            {
                dropdown.SetValueWithoutNotify((int)ClientLanguageService.Current);
                return;
            }

            if (first)
            {
                dropdown.onValueChanged.AddListener(OnLanguageDropdownChanged);
            }

            string[] labels = ClientLanguageUtility.GetDropdownLabels();
            List<TMP_Dropdown.OptionData> options = new List<TMP_Dropdown.OptionData>(labels.Length);
            for (int index = 0; index < labels.Length; index++)
            {
                options.Add(new TMP_Dropdown.OptionData(labels[index]));
            }

            dropdown.ClearOptions();
            dropdown.AddOptions(options);
            dropdown.SetValueWithoutNotify((int)ClientLanguageService.Current);
            dropdown.RefreshShownValue();
        }

        private void OnLanguageDropdownChanged(int index)
        {
            ClientLanguageService.SetLanguage(ClientLanguageUtility.FromDropdownIndex(index));
        }

        private void EnsureAuthLanguageDropdown()
        {
            GameObject auth = FindSceneObject("Auth");
            if (auth == null || auth.GetComponentsInChildren<TMP_Dropdown>(true).Length > 0)
            {
                return;
            }

            GameObject languageGroup = FindSceneObject("Language");
            if (languageGroup == null || languageGroup.transform.IsChildOf(auth.transform))
            {
                return;
            }

            GameObject clone = Instantiate(languageGroup, auth.transform, false);
            clone.name = "Language";
            RectTransform cloneRect = clone.GetComponent<RectTransform>();
            if (cloneRect != null)
            {
                // Keep the language selector aligned with the sign-in card.
                cloneRect.anchoredPosition = new Vector2(420f, 344f);
                cloneRect.sizeDelta = new Vector2(510f, cloneRect.sizeDelta.y);
            }

            clone.SetActive(true);
        }

        private static GameObject FindSceneObject(string objectName)
        {
            Scene[] scenes = new Scene[SceneManager.sceneCount];
            for (int index = 0; index < scenes.Length; index++)
            {
                scenes[index] = SceneManager.GetSceneAt(index);
                if (!IsClientScene(scenes[index]))
                {
                    continue;
                }

                GameObject[] roots = scenes[index].GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    Transform[] transforms = roots[rootIndex].GetComponentsInChildren<Transform>(true);
                    for (int transformIndex = 0; transformIndex < transforms.Length; transformIndex++)
                    {
                        if (transforms[transformIndex].name == objectName)
                        {
                            return transforms[transformIndex].gameObject;
                        }
                    }
                }
            }

            return null;
        }

        private static bool IsLanguageDropdown(TMP_Dropdown dropdown)
        {
            if (dropdown.gameObject.name.IndexOf("Language", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            Transform parent = dropdown.transform.parent;
            for (int depth = 0; parent != null && depth < 3; depth++)
            {
                if (parent.name.IndexOf("Language", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                parent = parent.parent;
            }

            return false;
        }

        private static bool IsLoadedSceneObject(Component component)
        {
            return component != null && component.gameObject.scene.IsValid() && component.gameObject.scene.isLoaded;
        }
    }
}
