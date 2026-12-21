local s,id,S=c39753,39753,Era.Slime
function s.initial_effect(c)
	S.onSummon(c,0,CATEGORY_TOHAND+CATEGORY_SEARCH,function(e,tp)
		S.add(tp,S.choose(tp,aux.NecroValleyFilter(s.search),LOCATION_DECK+LOCATION_GRAVE,0,HINTMSG_ATOHAND))
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
	end)
	local b=S.effect(c,1,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,LOCATION_GRAVE,EVENT_PHASE+PHASE_BATTLE_START,CATEGORY_SPECIAL_SUMMON,function(e,tp)
		if not c:IsRelateToEffect(e) or Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local tc=S.choose(tp,Era.IsSeedbed,LOCATION_ONFIELD,LOCATION_ONFIELD)
		if tc then
			Era.Trigger(c,"slime_birth",tc,300)
			Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
		end
	end)
	b:SetCondition(function(e,tp) return Duel.GetTurnPlayer()~=tp end)
	b:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return S.count(tp)>0 and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,tp,LOCATION_GRAVE)
	end)
	local t=S.effect(c,2,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,EVENT_BATTLE_DESTROYED,CATEGORY_CONTROL,function(e,tp)
		local tc=c:GetReasonCard()
		if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() and Duel.GetControl(tc,tp)>0 then
			Era.MarkSeedbed(tc)
			Era.Trigger(c,"slime_seedbed",tc,300)
		end
	end)
	t:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		local tc=c:GetReasonCard()
		if chk==0 then return c:IsLocation(LOCATION_GRAVE) and tc and tc:IsLocation(LOCATION_MZONE)
			and tc:IsControler(1-tp) and Era.IsFemale(tc) and tc:IsControlerCanBeChanged()
			and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 end
		tc:CreateEffectRelation(e)
		Duel.SetOperationInfo(0,CATEGORY_CONTROL,tc,1,0,0)
	end)
end
function s.search(c)
	return (c:IsSetCard(SET_SLIME) or c:IsSetCard(SET_TENTACLE)) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
