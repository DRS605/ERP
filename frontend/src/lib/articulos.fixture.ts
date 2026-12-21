import type { Articulo } from "./articulos";

/** Artículo de ejemplo para las pruebas. */
export const ARTICULO: Articulo = {
  id: "p1", referencia: "LIBRO", nombre: "Libro técnico", tipo: "Bien", clase: "Mercaderia", precioUnitario: 24.5, precioCompra: 13.2, codigoIva: "IVA4",
  porcentajeIva: 4, codigoIvaCompra: null, sinRecargo: false, unidad: "ud", activo: true, proveedorHabitualId: "v1", controlarStock: true, stock: 120, unidadCompra: "caja", factorCompra: 12,
  unidadVenta: null, factorVenta: 1, seguimiento: "Ninguno", esCompuesto: false, productoPadreId: null, esPlantilla: false, variante: "", familia: null,
  familiaId: null, actividadNegocioId: "act1", stockMinimo: 20, stockMaximo: 150, pesoNeto: 0.62, pesoBruto: null, alto: null, ancho: null, fondo: null,
  paisOrigen: "ES", codigoIntrastat: null, codigoBarras: "9788412345674", marca: null, fabricante: null, plazoEntregaDias: 10, stockSeguridad: 5,
  proveedores: [{ proveedorId: "v1", precioCompra: 13.2, plazoEntregaDias: 10, referenciaProveedor: null, preferente: true, cantidadMinima: 0 }],
  descripcionCorta: null, descripcion: null, alias: "manual", observaciones: null, seVende: true, seCompra: true, tieneImagen: false,
  unidades: [{ unidad: "caja", cantidad: 12, enUnidad: null, factor: 12, tara: 0.4, pesoBruto: 7.84 }],
  codigosBarras: [{ codigo: "9788412345674", tipo: "Ean13", unidad: null, principal: true, factor: 1 }],
};
