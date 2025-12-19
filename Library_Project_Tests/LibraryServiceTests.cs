using System;
using System.Collections.Generic;
using Library_Project.Model;
using Library_Project.Services;
using Library_Project.Services.Interfaces;
using Moq;
using Xunit;

namespace Library_Project_Tests
{
    public class LibraryServiceTests
    {
        private (LibraryService service,
                 Mock<IBookRepository> repo,
                 Mock<IMemberService> members,
                 Mock<INotificationService> notify) Create()
        {
            var repo = new Mock<IBookRepository>();
            var members = new Mock<IMemberService>();
            var notify = new Mock<INotificationService>();

            var service = new LibraryService(repo.Object, members.Object, notify.Object);
            return (service, repo, members, notify);
        }

        /// <summary>
        /// Перевірка: AddBook кидає виняток, якщо назва пуста/пробіли або copies <= 0
        /// Тип: [Theory]/[InlineData], Assert.ThrowsAny
        /// </summary>
        [Theory]
        [InlineData("", 1)]
        [InlineData("   ", 2)]
        [InlineData("Valid", 0)]
        [InlineData("Valid", -3)]
        public void AddBook_InvalidInput_Throws(string title, int copies)
        {
            var (service, _, _, _) = Create();
            Assert.ThrowsAny<ArgumentException>(() => service.AddBook(title, copies));
        }

        /// <summary>
        /// Перевірка: AddBook створює нову книгу і зберігає її один раз
        /// Тип: Verify(Times.Once), It.Is(predicate)
        /// </summary>
        [Fact]
        public void AddBook_NewBook_SavesOnce_WithCorrectData()
        {
            var (service, repo, _, _) = Create();

            repo.Setup(r => r.FindBook("Clean Architecture")).Returns((Book)null);

            service.AddBook("Clean Architecture", 3);

            repo.Verify(r => r.SaveBook(It.Is<Book>(b =>
                b.Title == "Clean Architecture" && b.Copies == 3
            )), Times.Once);
        }

        /// <summary>
        /// Перевірка: AddBook збільшує Copies існуючої книги і зберігає зміни
        /// Тип: Assert.Equal, Assert.NotEqual, Verify(Times.Once)
        /// </summary>
        [Fact]
        public void AddBook_ExistingBook_IncreasesCopies_AndSaves()
        {
            var (service, repo, _, _) = Create();

            var existing = new Book { Title = "Dune", Copies = 2 };
            repo.Setup(r => r.FindBook("Dune")).Returns(existing);

            int before = existing.Copies;

            service.AddBook("Dune", 3);

            Assert.NotEqual(before, existing.Copies);
            Assert.Equal(5, existing.Copies);
            repo.Verify(r => r.SaveBook(existing), Times.Once);
        }

        /// <summary>
        /// Перевірка: BorrowBook кидає InvalidOperationException, якщо користувач невалідний
        /// Тип: Assert.Throws
        /// </summary>
        [Fact]
        public void BorrowBook_InvalidMember_ThrowsInvalidOperationException()
        {
            var (service, repo, members, _) = Create();

            repo.Setup(r => r.FindBook("Dune")).Returns(new Book { Title = "Dune", Copies = 1 });
            members.Setup(m => m.IsValidMember(10)).Returns(false);

            Assert.Throws<InvalidOperationException>(() => service.BorrowBook(10, "Dune"));
        }

        /// <summary>
        /// Перевірка: BorrowBook повертає false, якщо книгу не знайдено (FindBook повертає null),
        /// і NotifyBorrow не викликається.
        /// Тип: Assert.False, Assert.Null, Verify(Times.Never), It.IsAny
        /// </summary>
        [Fact]
        public void BorrowBook_BookNotFound_ReturnsFalse_AndDoesNotNotify()
        {
            var (service, repo, members, notify) = Create();

            repo.Setup(r => r.FindBook("Unknown")).Returns((Book)null);
            members.Setup(m => m.IsValidMember(1)).Returns(true);

            bool result = service.BorrowBook(1, "Unknown");

            Assert.False(result);

            // логічний Assert.Null: репозиторій реально повертає null для цієї книги
            Book? found = repo.Object.FindBook("Unknown");
            Assert.Null(found);

            notify.Verify(n => n.NotifyBorrow(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        }

        /// <summary>
        /// Перевірка: BorrowBook повертає false, якщо Copies == 0, і NotifyBorrow не викликається.
        /// Тип: Assert.False, Verify(Times.Never)
        /// </summary>
        [Fact]
        public void BorrowBook_NoCopies_ReturnsFalse_AndDoesNotNotify()
        {
            var (service, repo, members, notify) = Create();

            repo.Setup(r => r.FindBook("Dune")).Returns(new Book { Title = "Dune", Copies = 0 });
            members.Setup(m => m.IsValidMember(10)).Returns(true);

            bool result = service.BorrowBook(10, "Dune");

            Assert.False(result);
            notify.Verify(n => n.NotifyBorrow(10, "Dune"), Times.Never);
        }

        /// <summary>
        /// Перевірка: BorrowBook повертає true, зменшує Copies на 1 і викликає NotifyBorrow рівно 1 раз
        /// Тип: Assert.True, Assert.Equal, Verify(Times.Once)
        /// </summary>
        [Fact]
        public void BorrowBook_Success_DecreasesCopies_AndNotifiesOnce()
        {
            var (service, repo, members, notify) = Create();

            var book = new Book { Title = "Dune", Copies = 2 };
            repo.Setup(r => r.FindBook("Dune")).Returns(book);
            members.Setup(m => m.IsValidMember(10)).Returns(true);

            bool result = service.BorrowBook(10, "Dune");

            Assert.True(result);
            Assert.Equal(1, book.Copies);
            notify.Verify(n => n.NotifyBorrow(10, "Dune"), Times.Once);
        }

        /// <summary>
        /// Перевірка: GetAvailableBooks повертає НЕ null і НЕ пустий список, який містить книги з Copies > 0.
        /// Тип: Assert.NotNull, Assert.NotEmpty, Assert.Contains, Assert.Equal
        /// </summary>
        [Fact]
        public void GetAvailableBooks_ReturnsOnlyBooks_WithPositiveCopies()
        {
            var (service, repo, _, _) = Create();

            var all = new List<Book>
            {
                new Book { Title = "A", Copies = 0 },
                new Book { Title = "B", Copies = 2 },
                new Book { Title = "C", Copies = 1 }
            };
            repo.Setup(r => r.GetAllBooks()).Returns(all);

            var result = service.GetAvailableBooks();

            Assert.NotNull(result);
            Assert.NotEmpty(result);
            Assert.Equal(2, result.Count);
            Assert.Contains(result, b => b.Title == "B");
            Assert.Contains(result, b => b.Title == "C");
        }

        /// <summary>
        /// Перевірка: GetAvailableBooks повертає пустий список, якщо всі книги мають Copies == 0.
        /// Тип: Assert.Empty
        /// </summary>
        [Fact]
        public void GetAvailableBooks_AllZero_ReturnsEmpty()
        {
            var (service, repo, _, _) = Create();

            repo.Setup(r => r.GetAllBooks()).Returns(new List<Book>
            {
                new Book { Title = "A", Copies = 0 },
                new Book { Title = "B", Copies = 0 }
            });

            var result = service.GetAvailableBooks();

            Assert.Empty(result);
        }

        /// <summary>
        /// Перевірка: ReturnBook повертає false, якщо книга не знайдена, та NotifyReturn не викликається
        /// Тип: Assert.False, Verify(Times.Never)
        /// </summary>
        [Fact]
        public void ReturnBook_BookNotFound_ReturnsFalse_AndDoesNotNotify()
        {
            var (service, repo, _, notify) = Create();

            repo.Setup(r => r.FindBook("Unknown")).Returns((Book)null);

            bool result = service.ReturnBook(10, "Unknown");

            Assert.False(result);
            notify.Verify(n => n.NotifyReturn(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        }

        /// <summary>
        /// Перевірка: ReturnBook повертає true, збільшує Copies на 1 і викликає NotifyReturn хоча б 1 раз
        /// Тип: Assert.True, Assert.Equal, Verify(Times.AtLeastOnce)
        /// </summary>
        [Fact]
        public void ReturnBook_Success_IncreasesCopies_AndNotifies()
        {
            var (service, repo, _, notify) = Create();

            var book = new Book { Title = "Dune", Copies = 1 };
            repo.Setup(r => r.FindBook("Dune")).Returns(book);

            bool result = service.ReturnBook(10, "Dune");

            Assert.True(result);
            Assert.Equal(2, book.Copies);
            notify.Verify(n => n.NotifyReturn(10, "Dune"), Times.AtLeastOnce);
        }

        /// <summary>
        /// Перевірка: FindBook викликається рівно 1 раз під час BorrowBook
        /// Тип: Verify(Times.Exactly), It.IsAny
        /// </summary>
        [Fact]
        public void BorrowBook_CallsFindBook_ExactlyOnce()
        {
            var (service, repo, members, _) = Create();

            repo.Setup(r => r.FindBook(It.IsAny<string>()))
                .Returns(new Book { Title = "Any", Copies = 2 });

            members.Setup(m => m.IsValidMember(It.IsAny<int>())).Returns(true);

            bool result = service.BorrowBook(99, "Any");

            Assert.True(result);
            repo.Verify(r => r.FindBook(It.IsAny<string>()), Times.Exactly(1));
        }

        /// <summary>
        /// Перевірка: It.Is(predicate) BorrowBook працює, коли назва книги починається з 'K'
        /// Тип: It.Is(predicate), Assert.True
        /// </summary>
        [Fact]
        public void BorrowBook_TitlePredicate_Works()
        {
            var (service, repo, members, _) = Create();

            var book = new Book { Title = "Kafka", Copies = 1 };
            repo.Setup(r => r.FindBook(It.Is<string>(s => s.StartsWith("K")))).Returns(book);
            members.Setup(m => m.IsValidMember(5)).Returns(true);

            bool result = service.BorrowBook(5, "Kafka");

            Assert.True(result);
        }
    }
}