local s,id,T=c59931,59931,Era.Tentacle
function s.initial_effect(c)
	T.contact(c,2)
	T.effect(c,2,EFFECT_TYPE_QUICK_O,EVENT_FREE_CHAIN,LOCATION_MZONE,s.destroy,s.available,nil,T.pay)
end
function s.available(e,tp) return Duel.IsExistingMatchingCard(Card.IsDestructable,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
function s.destroy(e,tp)
	local g=T.select(tp,HINTMSG_DESTROY,Card.IsDestructable,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	if #g>0 then Duel.Destroy(g,REASON_EFFECT) end
end
