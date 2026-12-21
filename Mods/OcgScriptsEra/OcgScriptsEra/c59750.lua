local s,id,S=c59750,59750,Era.Slime
function s.initial_effect(c)
	S.fusion(c)
	local a=Effect.CreateEffect(c)
	a:SetType(EFFECT_TYPE_SINGLE)
	a:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	a:SetRange(LOCATION_MZONE)
	a:SetCode(EFFECT_UPDATE_ATTACK)
	a:SetValue(function()
		local n=Duel.GetMatchingGroupCount(function(tc)
			return tc:IsType(TYPE_MONSTER) and (tc:IsSetCard(SET_SLIME) or Era.IsFemale(tc))
		end,c:GetControler(),LOCATION_GRAVE,0,nil)
		return math.min(n,5)*300
	end)
	c:RegisterEffect(a)
	local opts={own=LOCATION_MZONE,opp=LOCATION_MZONE,first=true}
	local q=S.effect(c,2,EFFECT_TYPE_QUICK_O,LOCATION_MZONE,EVENT_FREE_CHAIN,CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON,function(e,tp)
		S.fuse(e,tp,opts)
	end)
	q:SetCondition(function() return Duel.IsMainPhase() end)
	q:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local function payment(tc)
			if tc==c or not Era.IsSeedbed(tc) or not tc:IsAbleToGraveAsCost() then return false end
			return S.fusionTarget({own=LOCATION_MZONE,opp=LOCATION_MZONE,first=true,exclude=tc})(e,tp,eg,ep,ev,re,r,rp,0)
		end
		if chk==0 then return Duel.IsExistingMatchingCard(payment,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
		Duel.SendtoGrave(S.choose(tp,payment,LOCATION_ONFIELD,LOCATION_ONFIELD,HINTMSG_TOGRAVE),REASON_COST)
	end)
	q:SetTarget(S.fusionTarget(opts))
end
