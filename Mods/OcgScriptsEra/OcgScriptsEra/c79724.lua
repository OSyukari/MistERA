--EcM One More Shot (79724)
local s,id=GetID()
function s.initial_effect(c)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_PAY_LPCOST)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCondition(s.condition)
	e1:SetCost(s.cost)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return ep==tp
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,1000) end
	Duel.PayLPCost(tp,1000)
end
function s.spfilter(c,e,tp)
	return c:IsFaceup() and Era.EcM.IsPendulum(c)
		and Era.GetLocationCountFromExFree(tp,tp,nil,c)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_EXTRA,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_EXTRA,0,1,1,nil,e,tp)
	local tc=g:GetFirst()
	if tc and Era.SpecialSummonFromExFree(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.NotifyCards(tp,nil,{tc})
		Stage.Notify("duel:79724:encore",tp,0,0,1,Era.OriginOwner(tc),Era.OriginCode(tc))
		-- 79724_EcMワンモア・ショット.ERB L117: calls ENCOMATE_EX_EROTICS (records history + triggers 79720:ex_sex) after encore.
		Era.EcM.TriggerExSex(tp,tc)
		Era.EcM.AddExtraAttack(tp,tc:GetOriginalCode(),e:GetHandler())
		Era.EcM.Powerup(tp,tc:GetOriginalCode(),e:GetHandler())
	end
end
