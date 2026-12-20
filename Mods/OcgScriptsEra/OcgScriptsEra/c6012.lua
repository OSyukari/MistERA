-- Justice Task Force Vice-President Hasumi
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	for _,code in ipairs({EFFECT_CANNOT_SUMMON,EFFECT_CANNOT_MSET,EFFECT_SPSUMMON_CONDITION}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		e:SetCode(code)
		if code==EFFECT_SPSUMMON_CONDITION then
			e:SetValue(function(e,re) return re and re:GetHandler()==e:GetHandler() end)
		end
		c:RegisterEffect(e)
	end
	c:RegisterEffect(tr.effect(c,1,EFFECT_TYPE_IGNITION,nil,LOCATION_HAND+LOCATION_GRAVE,s.summon,tr.canSelf,nil,s.cost))
	c:RegisterEffect(tr.effect(c,2,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F,EVENT_SPSUMMON_SUCCESS,nil,s.search))
end
function s.fairy(c) return c:IsType(TYPE_MONSTER) and c:IsRace(RACE_FAIRY) end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Duel.GetMatchingGroup(Card.IsAbleToGraveAsCost,tp,LOCATION_HAND,0,nil)
	if chk==0 then return #g>=2 and g:IsExists(s.fairy,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local sg=g:FilterSelect(tp,s.fairy,1,1,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	sg:Merge(g:Select(tp,1,1,sg:GetFirst()))
	local halve=sg:IsExists(Card.IsCode,1,nil,id)
	local c=e:GetHandler()
	Duel.SendtoGrave(sg,REASON_COST)
	if sg:IsContains(c) then c:CreateEffectRelation(e) end
	if halve then Duel.SetLP(tp,math.floor(Duel.GetLP(tp)/2)) end
end
function s.summon(e,tp)
	if tr.self(e,tp) then tr.lock(e:GetHandler(),tp,false) end
end
function s.search(e,tp)
	tr.search(tp,function(c) return c:IsSetCard(Era.SET_JUSTICETASKFORCE) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand() end)
end
