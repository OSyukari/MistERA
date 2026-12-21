local s,id,T=c39700,39700,Era.Tentacle
function s.initial_effect(c)
	local e=T.effect(c,1,T.watch,EVENT_SUMMON_SUCCESS,LOCATION_GRAVE,s.ambush,s.ready,s.summoned)
	local sp=e:Clone()
	sp:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(sp)
	T.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND,
		function(e,tp) T.add(tp,s.search,LOCATION_DECK) end,
		function(e,tp) return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end,nil,s.cost)
	T.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.release,s.carrying)
end
function s.summoned(e,tp,eg)
	return T.palace(tp) and eg:IsExists(Card.IsSummonPlayer,1,nil,1-tp)
end
function s.ready(e,tp)
	return T.canSelf(e,tp) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil)
end
function s.ambush(e,tp)
	local c=e:GetHandler()
	if not T.self(e,tp) then return end
	local tc=T.select(tp,HINTMSG_EQUIP,Card.IsFaceup,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if tc and T.equip(c,tp,tc,c) then Era.Trigger(c,"ambush",tc,200) end
end
function s.search(tc) return T.card(tc) and tc:IsType(TYPE_SPELL+TYPE_TRAP) and tc:IsAbleToHand() end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToGraveAsCost() end
	Duel.SendtoGrave(e:GetHandler(),REASON_COST)
end
function s.monster(tc) return tc:GetOriginalType()&TYPE_MONSTER~=0 end
function s.carrying(e,tp) return e:GetHandler():GetEquipGroup():IsExists(s.monster,1,nil) end
function s.release(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local g=c:GetEquipGroup():Filter(s.monster,nil)
	for tc in aux.Next(g) do
		if not Era.IsFemale(tc) then Duel.Destroy(tc,REASON_EFFECT)
		elseif Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_REMOVED) and Era.PlaceSeedbed(tc,tp) then
			Era.Trigger(c,"seedbed",tc,400)
		end
	end
end
