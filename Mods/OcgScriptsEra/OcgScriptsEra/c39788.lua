--ルードラゴンメイド『チェイム』 (Lewd Dragonmaid "Chamber")
function c39788.initial_effect(c)
	Era.InitLewdDragonmaid(c,39788,ATTRIBUTE_DARK,900,{32600024,12163590,2058,12058},12163590)
	--① On Xyz Summon: Place 1 Continuous Spell/Trap from hand or GY face-up on your field
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(39788,1))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,39788)
	e1:SetCondition(c39788.plcon)
	e1:SetTarget(c39788.pltg)
	e1:SetOperation(c39788.plop)
	c:RegisterEffect(e1)
	--② Quick, Main Phase (or any phase if Awakened): +1 Xyz material, banish 1 "Dragonmaid" Normal Spell/Trap from GY, apply its activation effect
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(39788,2))
	e2:SetCategory(CATEGORY_REMOVE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e2:SetCountLimit(1,39788+100000)
	e2:SetCondition(c39788.cpcon)
	e2:SetTarget(c39788.cptg)
	e2:SetOperation(c39788.cpop)
	c:RegisterEffect(e2)
end
function c39788.plcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_XYZ)
end
function c39788.plfilter(c,tp)
	return (c:IsType(TYPE_CONTINUOUS) and c:IsType(TYPE_SPELL+TYPE_TRAP)) and not c:IsForbidden()
		and c:CheckUniqueOnField(tp)
end
function c39788.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(c39788.plfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,1,nil,tp) end
end
function c39788.plop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39788.plfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,1,1,nil,tp)
	local tc=g:GetFirst()
	if tc then
		Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true)
	end
end
function c39788.cpcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsMainPhase() or Era.IsDragonmaidAwakened(e:GetHandler())
end
function c39788.cpfilter(c)
	return c:IsSetCard(SET_DRAGONMAID) and (c:GetType()==TYPE_SPELL or c:GetType()==TYPE_TRAP)
		and c:IsAbleToRemove() and c:CheckActivateEffect(false,true,false)~=nil
end
function c39788.cptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39788.cpfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39788.cpfilter),tp,LOCATION_GRAVE,0,1,1,nil)
	local tc=g:GetFirst()
	local te,ceg,cep,cev,cre,cr,crp=tc:CheckActivateEffect(false,true,true)
	Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)
	e:SetProperty(te:GetProperty())
	local tg=te:GetTarget()
	if tg then tg(e,tp,ceg,cep,cev,cre,cr,crp,1) end
	te:SetLabelObject(e:GetLabelObject())
	e:SetLabelObject(te)
	Duel.ClearOperationInfo(0)
end
function c39788.cpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsFaceup() then
		Era.AddXyzMaterial(c,tp,1)
		Era.Trigger(c,"feed",c,0,c)
	end
	local te=e:GetLabelObject()
	if not te then return end
	e:SetLabelObject(te:GetLabelObject())
	local op=te:GetOperation()
	if op then op(e,tp,eg,ep,ev,re,r,rp) end
end
