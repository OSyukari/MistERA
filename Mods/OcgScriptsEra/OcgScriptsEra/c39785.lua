--ルードラゴンメイド『ハスキー』 (Lewd Dragonmaid "House")
function c39785.initial_effect(c)
	Era.InitLewdDragonmaid(c,39785,ATTRIBUTE_LIGHT,900,{41232647,24799107,2055,42055},nil)
	--① On Xyz Summon: SS 1 other "Dragonmaid" Xyz from Extra Deck, effects negated this turn
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(39785,1))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39785)
	e1:SetCondition(c39785.spcon)
	e1:SetTarget(c39785.sptg)
	e1:SetOperation(c39785.spop)
	c:RegisterEffect(e1)
	--② Quick: When opponent activates a monster effect: +1 Xyz material, negate & destroy; if Female & had 2+ mats, SS copy from opp GY as "Maid"
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(39785,2))
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39785+100000)
	e2:SetCondition(c39785.negcon)
	e2:SetTarget(c39785.negtg)
	e2:SetOperation(c39785.negop)
	c:RegisterEffect(e2)
end
function c39785.spcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ)
end
function c39785.spfilter(c,e,tp)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_XYZ) and not c:IsCode(39785)
		and c:IsCanBeSpecialSummoned(e,0,tp,true,false) and Duel.GetLocationCountFromEx(tp,tp,nil,c)>0
end
function c39785.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39785.spfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function c39785.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,c39785.spfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,tp,tp,true,false,POS_FACEUP) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e1,true)
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e2,true)
	end
	Duel.SpecialSummonComplete()
end
function c39785.negcon(e,tp,eg,ep,ev,re,r,rp)
	return not e:GetHandler():IsStatus(STATUS_BATTLE_DESTROYED)
		and ep==1-tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
end
function c39785.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function c39785.recfilter(c,e,tp,code)
	return c:IsCode(code) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39785.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local had2=c:IsRelateToEffect(e) and c:IsFaceup() and c:GetOverlayCount()>=2
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"feed",c,0,c)
	end
	local rc=re:GetHandler()
	local wasFemale=rc and Era.IsFemale(rc)
	local rcode=rc and rc:GetCode() or 0
	if Duel.NegateActivation(ev) and rc and rc:IsRelateToEffect(re) and Duel.Destroy(eg,REASON_EFFECT)>0 then
		if had2 and wasFemale and rcode>0 and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
			local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(c39785.recfilter),tp,0,LOCATION_GRAVE,nil,e,tp,rcode)
			if #g>0 then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
				local sc=g:Select(tp,1,1,nil):GetFirst()
				if sc and Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP)>0 then
					local em=Effect.CreateEffect(c)
					em:SetType(EFFECT_TYPE_SINGLE)
					em:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
					em:SetCode(EFFECT_ADD_SETCODE)
					em:SetValue(SET_MAID)
					em:SetReset(RESET_EVENT+RESETS_STANDARD)
					sc:RegisterEffect(em)
					Era.Trigger(c,"recruit",sc,0,c)
				end
			end
		end
	end
end
