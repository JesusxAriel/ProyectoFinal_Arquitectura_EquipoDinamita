using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Proveedores.Infrastructure.Mongo;

public sealed class ProveedorDocument
{
    [BsonId]
    public ObjectId Id { get; set; }

    [BsonElement("version")]
    public long Version { get; set; }

    [BsonElement("nombreEmpresa")]
    public string NombreEmpresa { get; set; } = string.Empty;

    [BsonElement("nombreNormalizado")]
    public string NombreNormalizado { get; set; } = string.Empty;

    [BsonElement("numeroEmpresa")]
    public string NumeroEmpresa { get; set; } = string.Empty;

    [BsonElement("correoReferencia")]
    [BsonIgnoreIfNull]
    public string? CorreoReferencia { get; set; }

    [BsonElement("esAutogestionado")]
    public bool EsAutogestionado { get; set; }

    [BsonElement("estaActivo")]
    public bool EstaActivo { get; set; }

    [BsonElement("idUsuarioAdmin")]
    public string IdUsuarioAdmin { get; set; } = string.Empty;

    [BsonElement("idUsuarioActualizacion")]
    [BsonIgnoreIfNull]
    public string? IdUsuarioActualizacion { get; set; }

    [BsonElement("fechaCreacion")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime FechaCreacion { get; set; }

    [BsonElement("fechaActualizacion")]
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    [BsonIgnoreIfNull]
    public DateTime? FechaActualizacion { get; set; }

    [BsonElement("origenSeed")]
    [BsonIgnoreIfNull]
    public string? OrigenSeed { get; set; }
}
