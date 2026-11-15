# Ek-16 doğrulama modülü sınıf diyagramı

```mermaid
classDiagram
    direction TB

    class Ek16DogrulamaServisi {
        -List~DogrulamaKurali~ _kurallar
        +Dogrula(Ek16BasvuruBilgileri bilgi) List~DogrulamaMesaji~
    }

    class DogrulamaKurali {
        <<abstract>>
        +KontrolEt(Ek16BasvuruBilgileri bilgi) IEnumerable~DogrulamaMesaji~*
    }

    class IletisimKurali {
        +KontrolEt(Ek16BasvuruBilgileri bilgi) IEnumerable~DogrulamaMesaji~
    }

    class KimlikKurali {
        +KontrolEt(Ek16BasvuruBilgileri bilgi) IEnumerable~DogrulamaMesaji~
    }

    Ek16DogrulamaServisi --> "*" DogrulamaKurali : _kurallar
    DogrulamaKurali <|-- IletisimKurali
    DogrulamaKurali <|-- KimlikKurali
```
