-- Hot Springs Development Dept. Megu
local s,G=c6029,Era.Gehenna
function s.initial_effect(c)
	local e=G.effect(c,1,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,EVENT_SUMMON_SUCCESS,nil,nil,
		nil,nil,s.target,s.set,EFFECT_FLAG_DELAY)
	local sp=e:Clone()
	sp:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(sp)
	local lv=Effect.CreateEffect(c)
	lv:SetType(EFFECT_TYPE_SINGLE)
	lv:SetCode(EFFECT_UPDATE_LEVEL)
	lv:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	lv:SetRange(LOCATION_MZONE)
	lv:SetCondition(function(e) return Duel.IsExistingMatchingCard(G.spring,e:GetHandlerPlayer(),LOCATION_SZONE,0,1,nil) end)
	lv:SetValue(2)
	c:RegisterEffect(lv)
	G.effect(c,3,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,CATEGORY_DESTROY,nil,nil,G.backrowTarget,s.destroy,EFFECT_FLAG_CARD_TARGET)
end
function s.filter(c)
	return G.st(c) and c:IsSSetable()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_DECK,0,1,nil) end
end
function s.set(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_DECK,0,1,1,nil):GetFirst()
	if tc and Duel.SSet(tp,tc)>0 then
		local lock=Effect.CreateEffect(e:GetHandler())
		lock:SetType(EFFECT_TYPE_SINGLE)
		lock:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_SET_AVAILABLE)
		lock:SetCode(EFFECT_CANNOT_TRIGGER)
		lock:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(lock,true)
	end
end
function s.destroy(e,tp)
	local tc=Duel.GetFirstTarget()
	if tc:IsRelateToEffect(e) then Duel.Destroy(tc,REASON_EFFECT) end
end
