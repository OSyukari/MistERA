local s,id,S=c99751,99751,Era.Slime
local function continuous(c)
	return c:IsFaceup() and c:IsSetCard(SET_SLIME) and c:IsType(TYPE_CONTINUOUS)
end
local function enabled(e)
	return Duel.IsExistingMatchingCard(continuous,e:GetHandlerPlayer(),LOCATION_SZONE,0,1,nil)
end
function s.initial_effect(c)
	local hand=Effect.CreateEffect(c)
	hand:SetType(EFFECT_TYPE_SINGLE)
	hand:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	hand:SetCondition(enabled)
	c:RegisterEffect(hand)
	for _,event in ipairs({EVENT_SUMMON_SUCCESS,EVENT_SPSUMMON_SUCCESS}) do
		for _,gy in ipairs({false,true}) do
			local e=S.effect(c,0,gy and EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O or EFFECT_TYPE_ACTIVATE,gy and LOCATION_GRAVE or nil,event,CATEGORY_DESTROY,s.resolve)
			e:SetProperty(EFFECT_FLAG_DELAY)
			if gy then
				e:SetCondition(enabled)
				e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
					if chk==0 then return c:IsAbleToDeckAsCost() end
					Duel.SendtoDeck(c,nil,SEQ_DECKBOTTOM,REASON_COST)
				end)
			end
			e:SetTarget(s.target)
		end
	end
end
function s.opp(tc,tp)
	return tc:IsSummonPlayer(1-tp) and tc:IsLocation(LOCATION_MZONE)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return eg and eg:IsExists(s.opp,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=eg:Filter(s.opp,nil,tp):Select(tp,1,1,nil):GetFirst()
	tc:CreateEffectRelation(e)
	e:SetLabelObject(tc)
	if not Era.IsFemale(tc) or Duel.GetLocationCount(tc:GetOwner(),LOCATION_SZONE)<=0 then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,tc,1,0,0)
	end
end
function s.resolve(e,tp)
	local tc=e:GetLabelObject()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsLocation(LOCATION_MZONE) then return end
	if Era.IsFemale(tc) and Duel.GetLocationCount(tc:GetOwner(),LOCATION_SZONE)>0 then
		if not S.place(e,tp,tc,300) then return end
	elseif Duel.Destroy(tc,REASON_EFFECT)==0 then return end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(S.recruit,tp,LOCATION_DECK,0,1,nil,e,tp)
		and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
		Duel.BreakEffect()
		local sc=S.choose(tp,S.recruit,LOCATION_DECK,0,HINTMSG_SPSUMMON,e,tp)
		if sc then Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP) end
	end
end
