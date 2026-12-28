--ゴブリン催眠部隊 (Goblin Hypnosis Squad)
function c39651.initial_effect(c)
	--① On Normal/Special Summon: SS 1 other Goblin from hand or GY
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SUMMON_SUCCESS)
	e1:SetCountLimit(1,39651)
	e1:SetTarget(c39651.sptg)
	e1:SetOperation(c39651.spop)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e1b)
	--② Your End Phase: take control of 1 opp female with ATK <= total ATK of your Goblins
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_CONTROL)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,39651+200000000)
	e2:SetCondition(c39651.ctcon)
	e2:SetTarget(c39651.cttg)
	e2:SetOperation(c39651.ctop)
	c:RegisterEffect(e2)
	--③ Either Standby Phase: gain 400 LP per female you control
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_RECOVER)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,39651+201000000)
	e3:SetCondition(c39651.reccon)
	e3:SetTarget(c39651.rectg)
	e3:SetOperation(c39651.recop)
	c:RegisterEffect(e3)
end
function c39651.spfilter(c,e,tp)
	return Era.IsGoblin(c) and not c:IsCode(39651) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function c39651.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39651.spfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
end
function c39651.spop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c39651.spfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,1,1,nil,e,tp)
	if #g>0 then
		Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)
	end
end
function c39651.gobatk(tp)
	local g=Duel.GetMatchingGroup(function(c) return c:IsFaceup() and Era.IsGoblin(c) end,tp,LOCATION_MZONE,0,nil)
	return g:GetSum(Card.GetAttack)
end
function c39651.ctfilter(c,atk)
	return Era.FemaleFilter(c) and c:GetAttack()<=atk and c:IsControlerCanBeChanged()
end
function c39651.ctcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function c39651.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	local atk=c39651.gobatk(tp)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(c39651.ctfilter,tp,0,LOCATION_MZONE,1,nil,atk) end
	Duel.SetOperationInfo(0,CATEGORY_CONTROL,nil,1,1-tp,LOCATION_MZONE)
end
function c39651.ctop(e,tp,eg,ep,ev,re,r,rp)
	local atk=c39651.gobatk(tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
	local g=Duel.SelectMatchingCard(tp,c39651.ctfilter,tp,0,LOCATION_MZONE,1,1,nil,atk)
	local tc=g:GetFirst()
	if tc and Duel.GetControl(tc,tp) then
		Era.Trigger(e:GetHandler(),"capture",tc)
	end
end
function c39651.reccon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(Era.FemaleFilter,tp,LOCATION_MZONE,0,1,nil)
end
function c39651.rectg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local ct=Duel.GetMatchingGroupCount(Era.FemaleFilter,tp,LOCATION_MZONE,0,nil)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,ct*400)
end
function c39651.recop(e,tp,eg,ep,ev,re,r,rp)
	local fg=Duel.GetMatchingGroup(Era.FemaleFilter,tp,LOCATION_MZONE,0,nil)
	if #fg>0 then
		Duel.Recover(tp,#fg*400,REASON_EFFECT)
		local gobCount=Duel.GetMatchingGroupCount(function(c) return c:IsFaceup() and Era.IsGoblin(c) end,tp,LOCATION_MZONE,0,nil)
		-- G1: L223-224 opening prints once per heal activation; skipOpening frame bit (1) suppresses repeats on heal_master and subsequent targets.
		local first=true
		for tc in aux.Next(fg) do
			local frame=first and 0 or 1
			Era.Trigger(e:GetHandler(),"heal",tc,gobCount,nil,tp,frame)
			Era.Trigger(e:GetHandler(),"heal_master",tc,300,nil,tp,1)
			first=false
		end
	end
end
