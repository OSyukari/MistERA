-- Justice Task Force Mashiro
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_HAND,s.destroy,nil,s.chain,s.cost))
	c:RegisterEffect(tr.effect(c,2,tr.trigger,EVENT_TO_GRAVE,nil,s.search,s.canSearch,s.sent))
end
function s.chain(e,tp,eg,ep,ev,re)
	return re:IsActiveType(TYPE_MONSTER) and Duel.GetChainInfo(ev,CHAININFO_TRIGGERING_LOCATION)==LOCATION_MZONE
		and re:GetHandler():IsLocation(LOCATION_MZONE)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToGraveAsCost() end
	Duel.SendtoGrave(e:GetHandler(),REASON_COST)
end
function s.destroy(e,tp,eg,ep,ev,re)
	local tc=re:GetHandler()
	if tc:IsRelateToEffect(re) and tc:IsLocation(LOCATION_MZONE) then Duel.Destroy(tc,REASON_EFFECT) end
end
function s.sent(e) return e:GetHandler():IsPreviousLocation(LOCATION_HAND+LOCATION_DECK) end
function s.filter(c)
	return c:IsSetCard(Era.SET_JUSTICETASKFORCE) and c:IsType(TYPE_MONSTER) and not c:IsCode(id) and c:IsAbleToHand()
end
function s.canSearch(e,tp) return Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
function s.search(e,tp) tr.search(tp,s.filter) end
