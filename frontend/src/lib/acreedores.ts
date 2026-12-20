import type { DescripcionTipoAcreedor, RegimenIvaProveedor } from "./tipos";

/** Parte fiscal que se propone para un acreedor de un tipo y con un NIF (como TiposAcreedor.Proponer del servidor). */
export interface PropuestaAcreedor {
  regimenIva: RegimenIvaProveedor;
  codigoIvaDefecto: string | null;
  porcentajeIrpf: number;
  claveRetencion: string | null;
}

const LETRAS_DNI = "TRWAGMYFPDXBNJZSQVHLCKE";

/**
 * ¿Se le retiene como a una persona física? Con un DNI o NIE con su letra correcta, un NIF especial
 * K/L/M, o el de una entidad en atribución de rentas (E comunidad de bienes, J sociedad civil). No con el
 * de una sociedad, sin NIF o con uno extranjero. El servidor, además, comprueba el control de los CIF.
 */
export function retieneComoPersonaFisica(nif: string | null | undefined): boolean {
  const v = (nif ?? "").toUpperCase().replace(/[^0-9A-Z]/g, "");
  if (v.length !== 9) return false;
  if (/^\d{8}[A-Z]$/.test(v)) return LETRAS_DNI[Number(v.slice(0, 8)) % 23] === v[8];
  if (/^[XYZ]\d{7}[A-Z]$/.test(v)) return LETRAS_DNI[Number("XYZ".indexOf(v[0]) + v.slice(1, 8)) % 23] === v[8];
  if (/^[KLM]\d{7}[A-Z]$/.test(v)) return true;
  return /^[EJ]\d{7}[0-9A-J]$/.test(v);
}

/** Propuesta fiscal del tipo para ese NIF: la retención de persona física o la de sociedad. */
export function proponerAcreedor(tipo: DescripcionTipoAcreedor, nif: string | null | undefined): PropuestaAcreedor {
  const irpf = retieneComoPersonaFisica(nif) ? tipo.irpfPersonaFisica : tipo.irpfEntidad;
  return { regimenIva: tipo.regimenIva, codigoIvaDefecto: tipo.codigoIvaDefecto, porcentajeIrpf: irpf, claveRetencion: irpf > 0 ? tipo.claveRetencion : null };
}

const NOMBRE_REGIMEN: Record<RegimenIvaProveedor, string> = {
  General: "IVA general",
  Intracomunitario: "adquisición intracomunitaria",
  Importacion: "importación",
  Exento: "exento de IVA",
  InversionSujetoPasivo: "inversión del sujeto pasivo",
  Agricultura: "REAGP",
};

/** Lo que se ha propuesto, para avisar en la ficha: «Retención del 15 % (G01) · IVA general». */
export function textoPropuesta(p: PropuestaAcreedor): string {
  const retencion = p.porcentajeIrpf > 0 ? `Retención del ${p.porcentajeIrpf.toLocaleString("es-ES")} %${p.claveRetencion ? ` (${p.claveRetencion})` : ""}` : "Sin retención";
  const porcentaje = /^IVA(\d+)$/.exec(p.codigoIvaDefecto ?? "");
  const iva =
    p.codigoIvaDefecto === "NOSUJETO" ? "sin IVA (no sujeto)"
      : porcentaje ? `IVA del ${porcentaje[1]} %`
        : p.codigoIvaDefecto ? `IVA ${p.codigoIvaDefecto}`
          : NOMBRE_REGIMEN[p.regimenIva];
  return `${retencion} · ${iva}`;
}
