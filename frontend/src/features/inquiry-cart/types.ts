export interface CreateInquiryRequest {
  customerName: string
  phone: string
  email: string | null
  message: string | null
  items: { productId: string; quantity: number }[]
}
export interface InquiryCreated {
  id: string
  requiresPrescription: boolean
}
/**
 * What the cart needs to know about a product it is given. Declared here (a structural subset of the
 * catalog's product) so this slice does not depend on the catalog slice, which depends on the cart.
 */
export interface CartProduct {
  id: string
  slug: string
  name: string
  price: number
  isPrescriptionOnly: boolean
}
