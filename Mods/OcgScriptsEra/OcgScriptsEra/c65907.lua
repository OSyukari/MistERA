-- Dress Code: Steel Lab Coat
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_SINGLE)
	e:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
	e:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	e:SetCondition(function(e) return Duel.IsExistingMatchingCard(Card.IsType,e:GetHandlerPlayer(),0,LOCATION_GRAVE,1,nil,TYPE_MONSTER) end)
	c:RegisterEffect(e)
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,s.revive,s.canRevive))
	c:RegisterEffect(tr.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_GRAVE,s.set,s.canSet))
end
function s.knight(c) return c:IsSetCard(Era.SET_REMEDIALKNIGHTS) and c:IsType(TYPE_MONSTER) end
function s.search(c) return s.knight(c) and c:IsAbleToHand() end
function s.filter(c,e,tp) return c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE) end
function s.canRevive(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil)
		and Duel.IsExistingMatchingCard(s.filter,tp,0,LOCATION_GRAVE,1,nil,e,tp)
end
function s.revive(e,tp)
	local c=e:GetHandler()
	tr.lock(c,tp,false)
	if not tr.search(tp,s.search) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,0,LOCATION_GRAVE,1,1,nil,e,tp):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,false,false,POS_FACEUP_DEFENSE) then
		tr.negate(c,tc)
		tr.returnLater(c,tc,tp)
		Duel.SpecialSummonComplete()
	end
end
function s.mill(c) return c:IsType(TYPE_MONSTER) and c:IsAbleToGrave() end
function s.canSet(e,tp)
	return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and e:GetHandler():IsSSetable()
		and Duel.IsExistingMatchingCard(function(c) return c:IsFaceup() and s.knight(c) end,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(s.mill,tp,0,LOCATION_DECK,1,nil)
end
function s.set(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsSSetable() or Duel.SSet(tp,c)==0 then return end
	local r=Effect.CreateEffect(c)
	r:SetType(EFFECT_TYPE_SINGLE)
	r:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	r:SetCode(EFFECT_LEAVE_FIELD_REDIRECT)
	r:SetReset(RESET_EVENT+RESETS_REDIRECT)
	r:SetValue(LOCATION_REMOVED)
	c:RegisterEffect(r)
	Duel.Hint(HINT_SELECTMSG,1-tp,HINTMSG_TOGRAVE)
	Duel.SendtoGrave(Duel.SelectMatchingCard(1-tp,s.mill,1-tp,LOCATION_DECK,0,1,1,nil),REASON_EFFECT)
end
